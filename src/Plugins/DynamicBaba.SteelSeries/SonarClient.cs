using System.IO;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Text.Json;

namespace DynamicBaba.SteelSeries;

/// <summary>Sonar'ın bu bilgisayardaki arayüzüne bağlanır. Adresi SteelSeries GG'den öğrenir.</summary>
internal sealed class SonarClient : IDisposable
{
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SteelSeries");

    /// <summary>GG adresini buraya yazar; sürüme göre biri veya ikisi bulunur. Değişken, denemede sahte sunucu içindir.</summary>
    public static readonly string[] Folders = Environment.GetEnvironmentVariable("DYNAMICBABA_SONAR_DIR") is { Length: > 0 } fake ? [fake] : [Path.Combine(Root, "GG"), Path.Combine(Root, "SteelSeries Engine 3")];

    public static readonly bool IsFake = Environment.GetEnvironmentVariable("DYNAMICBABA_SONAR_DIR") is { Length: > 0 };

    public const string AddressFile = "coreProps.json";

    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        // Kapalı porta bağlanmak Windows'ta iki saniye sürer; panel o kadar beklemesin.
        ConnectTimeout = TimeSpan.FromMilliseconds(700),
        SslOptions = new SslClientAuthenticationOptions
        {
            // GG'nin sertifikası kendinden imzalı. Adresler de yalnızca 127.0.0.1 olabilir (SonarJson).
            RemoteCertificateValidationCallback = (sender, _, _, errors) => errors == SslPolicyErrors.None
                || sender is SslStream { TargetHostName: "127.0.0.1" },
        },
    })
    {
        Timeout = TimeSpan.FromSeconds(4),
    };

    private Uri? _address;

    public bool IsConnected => _address is not null;

    public void Disconnect() => _address = null;

    /// <summary>Sonar'a boş bir bağlantı açık tutar; Sonar kapanınca Windows onu hemen koparır, yoklama gerekmez.</summary>
    /// <returns>Bağlantı kopunca biter. Sonar uzun süre boş duran bağlantıyı kendisi de kapatabilir.</returns>
    public async Task WaitForCloseAsync(CancellationToken ct)
    {
        try
        {
            using var line = new TcpClient();
            await line.ConnectAsync(Address.Host, Address.Port, ct);
            _ = await line.GetStream().ReadAsync(new byte[1], ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is SocketException or IOException or HttpRequestException)
        {
        }
    }

    /// <returns>GG veya Sonar çalışmıyorsa <c>false</c>.</returns>
    public async Task<bool> ConnectAsync(CancellationToken ct)
    {
        foreach (string folder in Folders)
        {
            try
            {
                string path = Path.Combine(folder, AddressFile);
                if (!File.Exists(path) || SonarJson.GgAddress(await File.ReadAllTextAsync(path, ct)) is not { } gg)
                    continue;
                string subApps = await _http.GetStringAsync(new Uri(gg, "subApps"), ct);
                if (SonarJson.SonarAddress(subApps) is not { } sonar)
                    continue;
                _address = sonar;
                return true;
            }
            catch (Exception e) when (IsUnavailable(e, ct))
            {
                // Dosya eski bir çalışmadan kalmış veya GG henüz açılıyor.
            }
        }
        return false;
    }

    /// <summary>Bağlantı yok, yarım dosya veya beklenmeyen yanıt: hepsi "şimdilik yok" demektir.</summary>
    public static bool IsUnavailable(Exception e, CancellationToken ct) => !ct.IsCancellationRequested
        && e is HttpRequestException or IOException or UnauthorizedAccessException or JsonException or OperationCanceledException;

    public async Task<SonarMode> ReadModeAsync(CancellationToken ct) => SonarJson.Mode(await GetAsync("mode", ct));

    public async Task<SonarState> ReadAsync(IReadOnlyList<SonarPreset> presets, CancellationToken ct)
    {
        var mode = await ReadModeAsync(ct);
        if (mode != SonarMode.Classic)
            return new SonarState(mode, [], null, [], null);
        string devices = await GetAsync("audioDevices", ct);
        var channels = SonarJson.Visible(await GetAsync("volumeSettings/classic", ct), SonarJson.HasAux(devices));
        var selected = SonarJson.Selected(await ReadConfigsAsync("configs/selected", ct));
        double? chatMix = null;
        try
        {
            chatMix = SonarJson.ChatMix(await GetAsync("v1/chatMix", ct));
        }
        catch (HttpRequestException e) when (e.StatusCode is not null)
        {
            // Adresi sürümden sürüme değişti; bulunamazsa yalnızca bu kaydırıcı gösterilmez.
        }
        var routes = new Dictionary<string, string>();
        try
        {
            routes = SonarJson.Routes(await GetAsync("classicRedirections", ct));
        }
        catch (HttpRequestException e) when (e.StatusCode is not null)
        {
            // Bu sürümde yok; çıkış seçimi Windows'ta kalır.
        }
        return new SonarState(mode, channels, chatMix, presets, selected) { Devices = SonarJson.Outputs(devices), Routes = routes };
    }

    /// <summary>Tek istek: ses değişirken art arda okunabilecek kadar ucuz.</summary>
    public async Task<SonarChannel[]> ReadVolumesAsync(bool hasAux, CancellationToken ct) =>
        SonarJson.Visible(await GetAsync("volumeSettings/classic", ct), hasAux);

    public async Task<SonarPreset[]> ReadPresetsAsync(CancellationToken ct) =>
        SonarJson.Favorites(await ReadConfigsAsync("configs", ct));

    public async Task PutAsync(string path, CancellationToken ct)
    {
        using var response = await _http.PutAsync(new Uri(Address, path), null, ct);
        response.EnsureSuccessStatusCode();
    }

    private Uri Address => _address ?? throw new HttpRequestException("Sonar bağlı değil");

    private Task<string> GetAsync(string path, CancellationToken ct) => _http.GetStringAsync(new Uri(Address, path), ct);

    private async Task<List<SonarConfig?>> ReadConfigsAsync(string path, CancellationToken ct)
    {
        using var response = await _http.GetAsync(new Uri(Address, path), HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var kept = new List<SonarConfig?>();
        await foreach (var config in JsonSerializer.DeserializeAsyncEnumerable<SonarConfig>(stream, JsonSerializerOptions.Web, ct))
        {
            if (config?.VirtualAudioDevice == SonarJson.PresetChannel)
                kept.Add(config);
        }
        return kept;
    }

    public void Dispose() => _http.Dispose();
}
