using System.Text.Json;
using System.Text.Json.Serialization;
using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.State;

/// <summary>Diske kaydedilen kullanıcı tercihleri.</summary>
/// <param name="Order">Sayfa sırası; o an yayında olmayan içerikler de yerini korur.</param>
/// <param name="Page">Panelde son açık kalan sayfa.</param>
/// <param name="DisabledModules">Kullanıcının kapattıkları. Kapalılar yazılır ki sonradan eklenen modüller açık gelsin.</param>
public sealed record IslandSettings(
    IReadOnlyList<ContentKey> Order,
    ContentKey? Page,
    IReadOnlyList<string> DisabledModules)
{
    public static IslandSettings Empty { get; } = new([], null, []);

    /// <summary>Dosya biçimi; alanlar eksik olabilir.</summary>
    private sealed record Saved(Key?[]? Order, Key? Page, string?[]? DisabledModules);

    private sealed record Key(string? Module, string? Content)
    {
        [JsonIgnore]
        public ContentKey? Valid => string.IsNullOrEmpty(Module) || string.IsNullOrEmpty(Content) ? null : new(Module, Content);
    }

    private static readonly JsonSerializerOptions Format = new(JsonSerializerOptions.Web) { WriteIndented = true };

    public string Serialize() => JsonSerializer.Serialize(new Saved(
        [.. Order.Select(k => new Key(k.ModuleId, k.ContentId))],
        Page is { } p ? new Key(p.ModuleId, p.ContentId) : null,
        [.. DisabledModules]), Format);

    /// <returns>Dosya bozuksa <c>null</c>; geçersiz tek tek kayıtlar atlanır.</returns>
    public static IslandSettings? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Saved>(json, Format) is { } saved
                ? new IslandSettings(
                    [.. (saved.Order ?? []).Select(k => k?.Valid).OfType<ContentKey>().Distinct()],
                    saved.Page?.Valid,
                    [.. (saved.DisabledModules ?? []).OfType<string>().Distinct(StringComparer.Ordinal)])
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
