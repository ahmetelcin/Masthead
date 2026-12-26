using System.Text.Json;

namespace DynamicBaba.SteelSeries;

public enum SonarMode { Classic, Streamer, Unknown }

public sealed record SonarChannel(string Id, double Volume, bool Muted);

/// <summary>Sonar'ın sesi gönderebileceği gerçek aygıt.</summary>
public sealed record SonarDevice(string Id, string Name);

public sealed record SonarPreset(string Id, string Name);

/// <summary>EQ ayarının yalnızca gereken alanları; asıl veri (yanıt 1 MB'tan büyük) okunmadan atlanır.</summary>
public sealed record SonarConfig(string? Id, string? Name, string? VirtualAudioDevice, bool? IsFavorite, double? FavoritePosition);

/// <param name="ChatMix">-1 = yalnızca oyun, 1 = yalnızca sohbet; aygıt desteklemiyorsa <c>null</c>.</param>
/// <param name="SelectedPreset">Medya kanalında seçili EQ ayarı.</param>
public sealed record SonarState(
    SonarMode Mode,
    IReadOnlyList<SonarChannel> Channels,
    double? ChatMix,
    IReadOnlyList<SonarPreset> Presets,
    SonarPreset? SelectedPreset)
{
    public IReadOnlyList<SonarDevice> Devices { get; init; } = [];

    /// <summary>Kanalın sesi hangi aygıta gidiyor; bu sürüm bildirmiyorsa boş.</summary>
    public IReadOnlyDictionary<string, string> Routes { get; init; } = new Dictionary<string, string>();
}

/// <summary>Sonar'ın yerel arayüzünün yanıtlarını okur. Resmî değildir; beklenmeyen alanlar atlanır.</summary>
public static class SonarJson
{
    /// <summary>EQ ayarları bu kanaldan gösterilir.</summary>
    public const string PresetChannel = "media";

    /// <summary>Bütün kanalların önündeki ana ses.</summary>
    public const string MasterId = "master";

    public const string AuxId = "aux";

    /// <summary>Gösterim sırası; adlar arayüzdeki kanal kimlikleridir.</summary>
    public static readonly string[] ChannelIds = ["game", "chatRender", "media", AuxId, "chatCapture"];

    /// <returns>GG adresi (127.0.0.1:port); dosya bozuk veya adres başka makineyse <c>null</c>.</returns>
    public static Uri? GgAddress(string coreProps)
    {
        using var doc = JsonDocument.Parse(coreProps);
        return Text(doc.RootElement, "ggEncryptedAddress") is { } address ? Local($"https://{address}") : null;
    }

    /// <returns>Sonar çalışmıyorsa <c>null</c>.</returns>
    public static Uri? SonarAddress(string subApps)
    {
        using var doc = JsonDocument.Parse(subApps);
        return Get(Get(doc.RootElement, "subApps"), "sonar") is { } sonar
            && Get(sonar, "isRunning") is { ValueKind: JsonValueKind.True }
            && Text(Get(sonar, "metadata"), "webServerAddress") is { } address ? Local(address) : null;
    }

    private static Uri? Local(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Host == "127.0.0.1"
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) ? uri : null;

    public static SonarMode Mode(string json) => json.Trim().Trim('"') switch
    {
        "classic" => SonarMode.Classic,
        "stream" or "streamer" => SonarMode.Streamer,
        _ => SonarMode.Unknown,
    };

    public static SonarChannel[] ClassicVolumes(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var devices = Get(doc.RootElement, "devices");
        var channels = new List<SonarChannel>();
        foreach (string id in ChannelIds)
        {
            if (Get(Get(devices, id), "classic") is { } values && Number(values, "volume") is { } volume)
                channels.Add(new SonarChannel(id, Math.Clamp(volume, 0, 1), Get(values, "muted") is { ValueKind: JsonValueKind.True }));
        }
        return [.. channels];
    }

    /// <summary>Bütün kanalları aynı oranda ölçekleyen ses; Sonar açıkken ses tuşları bunu değiştirir.</summary>
    public static SonarChannel? Master(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return Get(Get(doc.RootElement, "masters"), "classic") is { } values && Number(values, "volume") is { } volume
            ? new SonarChannel(MasterId, Math.Clamp(volume, 0, 1), Get(values, "muted") is { ValueKind: JsonValueKind.True }) : null;
    }

    /// <summary>
    /// Sonar'da eklenmemiş Aux kanalının sesi yine de okunur, ama sanal aygıtı yoktur; o kanal gösterilmez.
    /// </summary>
    public static bool HasAux(string audioDevices)
    {
        using var doc = JsonDocument.Parse(audioDevices);
        return doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.EnumerateArray()
            .Any(d => Text(d, "role") == AuxId && Get(d, "isVad") is { ValueKind: JsonValueKind.True });
    }

    public static SonarDevice[] Outputs(string audioDevices)
    {
        using var doc = JsonDocument.Parse(audioDevices);
        return doc.RootElement.ValueKind != JsonValueKind.Array ? [] : [.. doc.RootElement.EnumerateArray()
            .Where(d => Text(d, "dataFlow") == "render" && Text(d, "state") == "active" && Get(d, "isVad") is { ValueKind: JsonValueKind.False })
            .Where(d => Text(d, "id") is not null)
            .Select(d => new SonarDevice(Text(d, "id")!, Text(d, "friendlyName") ?? ""))];
    }

    /// <summary>Kanal → aygıt. Sonar burada sohbete "chat", mikrofona "mic" der.</summary>
    public static Dictionary<string, string> Routes(string redirections)
    {
        using var doc = JsonDocument.Parse(redirections);
        var routes = new Dictionary<string, string>();
        foreach (var r in doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray() : default)
        {
            if (Text(r, "id") is { } id && Text(r, "deviceId") is { Length: > 0 } device)
                routes[id] = device;
        }
        return routes;
    }

    /// <summary>Sayfada görünecek kanallar: ana ses, sonra kullanılanlar.</summary>
    public static SonarChannel[] Visible(string volumes, bool hasAux) =>
        [.. new[] { Master(volumes) }.OfType<SonarChannel>(), .. ClassicVolumes(volumes).Where(c => hasAux || c.Id != AuxId)];

    public static double? ChatMix(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return Text(doc.RootElement, "state") == "enabled" && Number(doc.RootElement, "balance") is { } balance
            ? Math.Clamp(balance, -1, 1) : null;
    }

    /// <summary>Medya kanalının favorileri, kullanıcının Sonar'daki sırasıyla.</summary>
    public static SonarPreset[] Favorites(IEnumerable<SonarConfig?> configs) => ForMedia(configs)
        .Where(c => c.IsFavorite == true)
        .OrderBy(c => c.FavoritePosition ?? double.MaxValue)
        .Select(c => new SonarPreset(c.Id!, c.Name ?? c.Id!)).ToArray();

    public static SonarPreset? Selected(IEnumerable<SonarConfig?> configs) =>
        ForMedia(configs).Select(c => new SonarPreset(c.Id!, c.Name ?? c.Id!)).FirstOrDefault();

    private static IEnumerable<SonarConfig> ForMedia(IEnumerable<SonarConfig?> configs) =>
        configs.OfType<SonarConfig>().Where(c => c.VirtualAudioDevice == PresetChannel && !string.IsNullOrEmpty(c.Id));

    private static JsonElement? Get(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var value) ? value : null;

    private static string? Text(JsonElement? parent, string name) =>
        Get(parent, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    private static double? Number(JsonElement? parent, string name) =>
        Get(parent, name) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;
}
