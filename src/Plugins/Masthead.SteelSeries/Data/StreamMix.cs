using System.Text.Json;

namespace Masthead.SteelSeries;

/// <summary>Yayıncı modunun iki karışımı; Sonar kişisel olana "monitoring", yayına giden için "streaming" der.</summary>
public static class StreamMix
{
    public const string Personal = "monitoring", Stream = "streaming";

    public static bool IsMix(string mix) => mix is Personal or Stream;
}

/// <param name="Monitoring">Kullanıcı yayın karışımını dinliyor mu; bu sürüm bildirmiyorsa <c>null</c>.</param>
/// <param name="Shared">"karışım/kanal" → kanal o karışıma gidiyor mu; bildirilmiyorsa <c>null</c>.</param>
public sealed record StreamMixes(
    IReadOnlyList<SonarChannel> Personal,
    IReadOnlyList<SonarChannel> Stream,
    bool? Monitoring,
    IReadOnlyDictionary<string, bool>? Shared)
{
    public IReadOnlyList<SonarChannel> Of(string mix) => mix == StreamMix.Stream ? Stream : Personal;

    public bool SameAs(StreamMixes other) => Monitoring == other.Monitoring
        && Personal.SequenceEqual(other.Personal) && Stream.SequenceEqual(other.Stream)
        && (Shared?.Count ?? -1) == (other.Shared?.Count ?? -1)
        && (Shared is null || Shared.All(s => other.Shared!.TryGetValue(s.Key, out bool on) && on == s.Value));
}

/// <summary>
/// Yayıncı modunun yanıtları. Adresler ve alanlar çalışan Sonar'dan GET ile ve SteelSeries-NET-API projesinden doğrulandı;
/// yayıncı modunda yalnızca "stream" bölümleri günceldir.
/// </summary>
public static class StreamJson
{
    /// <returns>Ana ses, sonra kanallar; kullanılmayan Aux yok.</returns>
    public static SonarChannel[] Volumes(string json, string mix, bool hasAux)
    {
        using var doc = JsonDocument.Parse(json);
        var channels = new List<SonarChannel>();
        Add(SonarJson.MasterId, Get(doc.RootElement, "masters"));
        var devices = Get(doc.RootElement, "devices");
        foreach (string id in SonarJson.ChannelIds.Where(c => hasAux || c != SonarJson.AuxId))
            Add(id, Get(devices, id));
        return [.. channels];

        void Add(string id, JsonElement? parent)
        {
            var values = Get(Get(parent, "stream"), mix);
            if (Get(values, "volume") is { ValueKind: JsonValueKind.Number } volume)
                channels.Add(new SonarChannel(id, Math.Clamp(volume.GetDouble(), 0, 1), Get(values, "muted") is { ValueKind: JsonValueKind.True }));
        }
    }

    public static Dictionary<string, bool>? Shared(string redirections)
    {
        using var doc = JsonDocument.Parse(redirections);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return null;
        var shared = new Dictionary<string, bool>();
        foreach (var entry in doc.RootElement.EnumerateArray())
        {
            if (Text(entry, "streamRedirectionId") is not { } mix || !StreamMix.IsMix(mix)
                || Get(entry, "status") is not { ValueKind: JsonValueKind.Array } status)
                continue;
            foreach (var role in status.EnumerateArray())
            {
                if (Text(role, "role") is { } channel && SonarJson.ChannelIds.Contains(channel)
                    && Get(role, "isEnabled") is { ValueKind: JsonValueKind.True or JsonValueKind.False } on)
                    shared[$"{mix}/{channel}"] = on.GetBoolean();
            }
        }
        return shared.Count > 0 ? shared : null;
    }

    public static bool? Flag(string json) => json.Trim() switch
    {
        "true" => true,
        "false" => false,
        _ => null,
    };

    private static JsonElement? Get(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var value) ? value : null;

    private static string? Text(JsonElement parent, string name) =>
        Get(parent, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
}
