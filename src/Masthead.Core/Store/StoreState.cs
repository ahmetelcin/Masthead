using System.Text.Json;
using Masthead.Core.Plugins;

namespace Masthead.Core.Store;

/// <summary>Mağazanın bu bilgisayarda hatırladıkları.</summary>
/// <param name="Serial">Görülen en yeni listenin sırası; daha eskisi kabul edilmez.</param>
/// <param name="Waiting">Ada yeniden açılınca kurulacakların, doğrulanmış özetleri.</param>
/// <param name="Counted">İndirme sayısına bir kez eklenenler; yeniden kurmak sayıyı şişirmesin.</param>
public sealed record StoreState(long Serial, IReadOnlyDictionary<string, string> Waiting, IReadOnlyList<string> Counted)
{
    /// <summary>Mağazadan kurulu olanlar; kullanıcının klasöre kendi eklediklerinden ayrı gösterilir.</summary>
    public IReadOnlyList<string> Installed { get; init; } = [];

    public static StoreState Empty { get; } = new(0, new Dictionary<string, string>(), []);

    private sealed record Saved(long Serial, Dictionary<string, string?>? Waiting, string?[]? Counted, string?[]? Installed);

    public string Serialize() => JsonSerializer.Serialize(new Saved(Serial, Waiting.ToDictionary(p => p.Key, p => (string?)p.Value), [.. Counted], [.. Installed]), JsonSerializerOptions.Web);

    public static StoreState Parse(string? json)
    {
        try
        {
            return json is not null && JsonSerializer.Deserialize<Saved>(json, JsonSerializerOptions.Web) is { } saved
                ? new StoreState(Math.Max(0, saved.Serial),
                    (saved.Waiting ?? []).Where(p => PluginManifest.IsId(p.Key) && p.Value is not null).ToDictionary(p => p.Key, p => p.Value!),
                    Ids(saved.Counted)) { Installed = Ids(saved.Installed) }
                : Empty;
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    private static string[] Ids(string?[]? ids) => [.. (ids ?? []).OfType<string>().Where(PluginManifest.IsId).Distinct()];

    public StoreState Wait(string id, string? hash)
    {
        var next = Waiting.Where(p => p.Key != id).ToDictionary(p => p.Key, p => p.Value);
        if (hash is not null)
            next[id] = hash;
        return this with { Waiting = next };
    }

    public StoreState Own(string id, bool installed) => this with { Installed = installed ? [.. Installed.Union([id])] : [.. Installed.Where(i => i != id)] };

    public StoreState Count(string id) => Counted.Contains(id) ? this : this with { Counted = [.. Counted, id] };
}
