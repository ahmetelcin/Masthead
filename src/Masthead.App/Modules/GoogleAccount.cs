using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Masthead.App.Logging;
using Masthead.App.Platform;
using Masthead.Core.Calendar;
using Masthead.Core.Languages;

namespace Masthead.App.Modules;

/// <summary>
/// Masthead'in Google'daki kaydı. Git'te olmayan <c>client_secret.json</c> derlerken exe'ye gömülür;
/// dosya yoksa giriş düğmesi görünmez.
/// </summary>
public sealed record GoogleClient(string Id, string Secret)
{
    public static GoogleClient? Load()
    {
        using var stream = typeof(GoogleClient).Assembly.GetManifestResourceStream("client_secret.json");
        if (stream is null)
            return null;
        try
        {
            using var doc = JsonDocument.Parse(stream);
            var client = doc.RootElement.GetProperty("installed");
            return new GoogleClient(client.GetProperty("client_id").GetString()!, client.GetProperty("client_secret").GetString()!);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            FileLog.Write("google", "Couldn't read client_secret.json"); // İçeriği günlüğe yazılmaz.
            return null;
        }
    }
}

/// <summary>
/// Kullanıcının Google girişi. Parola Google'ın kendi sayfasında yazılır; burada yalnızca takvim etkinliklerine izin veren
/// anahtar, şifreli olarak durur.
/// </summary>
/// <param name="path">Şifreli dosya; <c>null</c> ise saklanmaz.</param>
/// <param name="client"><c>null</c> ise giriş sunulmaz.</param>
/// <param name="host">Denemede Google yerine kullanılan adres.</param>
public sealed class GoogleAccount(string? path, GoogleClient? client, Action<Uri> openPage, string? host = null)
{
    private static readonly TimeSpan SignInTime = TimeSpan.FromMinutes(5), RevokeTime = TimeSpan.FromSeconds(10), Early = TimeSpan.FromMinutes(1);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 16 * 1024 * 1024 };
    private readonly SemaphoreSlim _refreshing = new(1, 1);
    private readonly SecretFile _file = new(path);
    private readonly string _signInPage = host is null ? "https://accounts.google.com/o/oauth2/v2/auth" : host + "/auth";
    private readonly string _tokenPage = host is null ? "https://oauth2.googleapis.com/token" : host + "/token";
    private readonly string _revokePage = host is null ? "https://oauth2.googleapis.com/revoke" : host + "/revoke";
    private readonly string _events = (host ?? "https://www.googleapis.com") + "/calendar/v3/calendars/primary/events";
    private volatile string? _refresh = client is null ? null : new SecretFile(path).Read();
    private volatile Access? _access;
    private CancellationTokenSource? _signingIn;

    private sealed record Access(string Token, long Until);

    public bool Available => client is not null;

    public bool SignedIn => _refresh is not null;

    public bool SigningIn => _signingIn is not null;

    /// <summary>Ayarlarda görünen durum; söylenecek bir şey yoksa boş.</summary>
    public string Status { get; private set; } = "";

    /// <summary>Giriş veya çıkış yapıldı.</summary>
    public event Action? Changed;

    /// <summary>Herhangi bir thread'den gelebilir.</summary>
    public event Action? StatusChanged;

    /// <summary>Tarayıcıda Google'ın izin sayfasını açar ve yanıtı bekler.</summary>
    public async Task SignInAsync()
    {
        if (client is null || SignedIn || SigningIn)
            return;
        using var stop = _signingIn = new CancellationTokenSource(SignInTime);
        Report(Texts.Get("google.choose"));
        string result;
        try
        {
            using var answer = new LoopbackAnswer();
            string state = Random(), verifier = Random();
            openPage(new Uri(_signInPage + GoogleCalendar.SignInQuery(client.Id, answer.Address, state, Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))))));
            var query = await answer.WaitAsync(state, stop.Token);
            result = query["code"] is { } code ? await ExchangeAsync(code, verifier, answer.Address, stop.Token) : Texts.Get("google.denied");
        }
        catch (OperationCanceledException)
        {
            result = Texts.Get("google.unfinished");
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException or SocketException or Win32Exception)
        {
            result = Texts.Get("google.tryLater");
            FileLog.Write("google", $"Sign-in failed: {Reason(e)}");
        }
        finally
        {
            _signingIn = null;
        }
        Report(result);
        if (SignedIn)
            Changed?.Invoke();
    }

    public void CancelSignIn() => _signingIn?.Cancel();

    /// <returns>Ayarlarda görünecek sonuç.</returns>
    private async Task<string> ExchangeAsync(string code, string verifier, string redirect, CancellationToken ct)
    {
        var (status, json) = await PostAsync(_tokenPage, ct, ("grant_type", "authorization_code"), ("code", code), ("code_verifier", verifier), ("redirect_uri", redirect));
        using var doc = JsonDocument.Parse(json);
        if (status != HttpStatusCode.OK || Text(doc, "refresh_token") is not { } refresh)
        {
            FileLog.Write("google", $"Sign-in rejected: {(int)status} {Text(doc, "error")}");
            return Texts.Get("google.rejected");
        }
        // İzin sayfasındaki kutu işaretlenmeden de devam edilebiliyor.
        if (Text(doc, "scope")?.Split(' ').Contains(GoogleCalendar.Scope, StringComparer.Ordinal) != true)
        {
            await RevokeAsync(refresh);
            return Texts.Get("google.noCalendar");
        }
        if (!_file.Write(refresh))
        {
            await RevokeAsync(refresh);
            return Texts.Get("google.notSaved");
        }
        Keep(doc);
        _refresh = refresh;
        return Texts.Get("general.connected");
    }

    /// <summary>Google'daki izni de kaldırır; internet yoksa yalnızca buradaki anahtar silinir.</summary>
    public async Task SignOutAsync()
    {
        string? refresh = _refresh;
        Forget("");
        if (refresh is not null && !await RevokeAsync(refresh))
            Report(Texts.Get("google.revokeFailed"));
    }

    private async Task<bool> RevokeAsync(string token)
    {
        try
        {
            using var stop = new CancellationTokenSource(RevokeTime);
            var (status, _) = await PostAsync(_revokePage, stop.Token, ("token", token));
            return status is HttpStatusCode.OK or HttpStatusCode.BadRequest; // 400: izin zaten kaldırılmış.
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            return false;
        }
    }

    private void Forget(string status)
    {
        _file.Write(null);
        _refresh = null;
        _access = null;
        Report(status);
        Changed?.Invoke();
    }

    /// <summary>Kullanıcının ana takviminin etkinliklerine istek yollar.</summary>
    /// <param name="address">Etkinlik adresinin devamı.</param>
    /// <returns>Giriş yoksa veya izin kaldırılmışsa <c>null</c>.</returns>
    public async Task<(HttpStatusCode Status, string Text)?> SendAsync(HttpMethod method, string address, string? body, CancellationToken ct)
    {
        for (bool again = false; ; again = true)
        {
            if (await AccessAsync(ct) is not { } token)
                return null;
            using var request = new HttpRequestMessage(method, _events + address)
            {
                Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) },
                Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json"),
            };
            using var response = await _http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized && !again)
            {
                _access = null;
                continue;
            }
            return (response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        }
    }

    private async Task<string?> AccessAsync(CancellationToken ct)
    {
        await _refreshing.WaitAsync(ct);
        try
        {
            if (_refresh is not { } refresh)
                return null;
            if (_access is { } access && Stopwatch.GetTimestamp() < access.Until)
                return access.Token;
            var (status, json) = await PostAsync(_tokenPage, ct, ("grant_type", "refresh_token"), ("refresh_token", refresh));
            using var doc = JsonDocument.Parse(json);
            if (status == HttpStatusCode.BadRequest && Text(doc, "error") == "invalid_grant")
            {
                // Beklerken çıkış yapılmış olabilir.
                if (_refresh == refresh)
                    Forget(Texts.Get("google.expired"));
                return null;
            }
            if (status != HttpStatusCode.OK)
                throw new HttpRequestException(null, null, status);
            return _refresh == refresh ? Keep(doc) : null;
        }
        finally
        {
            _refreshing.Release();
        }
    }

    private string? Keep(JsonDocument doc)
    {
        if (Text(doc, "access_token") is not { } token)
            return null;
        var life = TimeSpan.FromSeconds(doc.RootElement.TryGetProperty("expires_in", out var seconds) && seconds.TryGetInt32(out int s) ? s : 0) - Early;
        _access = new(token, Stopwatch.GetTimestamp() + (long)(life.TotalSeconds * Stopwatch.Frequency));
        return token;
    }

    private async Task<(HttpStatusCode Status, string Text)> PostAsync(string page, CancellationToken ct, params (string Name, string Value)[] fields)
    {
        // Adres satırına değil gövdeye: adresler yolda kaydedilebilir.
        using var content = new FormUrlEncodedContent([.. fields.Append(("client_id", client!.Id)).Append(("client_secret", client.Secret)).Select(f => KeyValuePair.Create(f.Item1, f.Item2))]);
        using var response = await _http.PostAsync(page, content, ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(ct));
    }

    public void Report(string status)
    {
        if (status == Status)
            return;
        Status = status;
        StatusChanged?.Invoke();
    }

    /// <summary>İleti adres taşıyabilir, günlüğe yalnızca türü yazılır.</summary>
    internal static string Reason(Exception e) => e is not HttpRequestException http ? e.GetType().Name
        : http.StatusCode?.ToString() ?? $"{http.HttpRequestError}{((e.GetBaseException() as System.Net.Sockets.SocketException) is { } socket ? $", {socket.SocketErrorCode}" : "")}";

    private static string? Text(JsonDocument doc, string name) =>
        doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Random() => Encode(RandomNumberGenerator.GetBytes(32));

    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
