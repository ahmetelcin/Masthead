using System.Text.Json;
using System.Text.RegularExpressions;
using Masthead.Core.Languages;

namespace Masthead.Core.Updates;

/// <param name="Glyph">Segoe Fluent Icons yazı tipindeki simge.</param>
public sealed record NewsItem(string? Glyph, string Title, string Text);

/// <summary>
/// Bir sürümün getirdikleri. Kaynağı <c>news.json</c>'dır: hem uygulamanın içindedir hem de sürümün GitHub'daki açıklamasında
/// görünmeyen bir yorum olarak durur, böylece kurulmamış sürümünki de okunur. Yalnızca düz yazı olarak gösterilir.
/// </summary>
/// <param name="Title">Sürümü anlatan başlık.</param>
public sealed partial record ReleaseNews(Version Version, string Title, IReadOnlyList<NewsItem> Items)
{
    private const int MaxItems = 8, MaxTitle = 70, MaxText = 240, MaxJson = 20_000, MaxOlder = 20;

    /// <param name="Older">Önceki sürümlerinki; arada atlanan sürüm varsa onlar da gösterilir. 1.0.4 bunu tanımaz, yok sayar.</param>
    private sealed record Saved(string? Version, Dictionary<string, SavedTexts?>? Texts, Saved?[]? Older);

    private sealed record SavedTexts(string? Title, SavedItem?[]? Items);

    private sealed record SavedItem(string? Glyph, string? Title, string? Text);

    [GeneratedRegex(@"<!--\s*news\s*(\{.*?\})\s*-->", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Comment();

    /// <summary>Bu derlemenin kendi yenilikleri.</summary>
    public static string Own { get; } = ReadOwn();

    /// <returns>Sürümün açıklamasındaki yenilikler; yoksa <c>null</c>.</returns>
    public static string? Find(string? body) =>
        body is not null && Comment().Match(body) is { Success: true } match && match.Groups[1].Length <= MaxJson ? match.Groups[1].Value : null;

    /// <summary>Seçili dilde yoksa İngilizcesini verir.</summary>
    /// <param name="after">Yalnızca bundan yeni sürümler; atlanan sürümlerinki de görünsün diye.</param>
    /// <returns>En yenisi başta. Bozuksa veya başka bir sürümünse boş.</returns>
    public static IReadOnlyList<ReleaseNews> Parse(string? json, Version version, Version? after = null)
    {
        try
        {
            if (json is null || JsonSerializer.Deserialize<Saved>(json, JsonSerializerOptions.Web) is not { } saved || Read(saved) is not { } first || first.Version != version)
                return [];
            return [first, .. (saved.Older ?? []).OfType<Saved>().Take(MaxOlder).Select(Read).OfType<ReleaseNews>()
                .Where(n => n.Version < version && (after is null || n.Version > after)).DistinctBy(n => n.Version).OrderByDescending(n => n.Version)];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static ReleaseNews? Read(Saved saved)
    {
        if (saved.Texts is not { } all || UpdateRules.ParseTag(saved.Version)?.Version is not { } version
            || (all.GetValueOrDefault(Language.Code) ?? all.GetValueOrDefault(Language.Fallback)) is not { } texts || Clip(texts.Title, MaxTitle) is not { } title)
            return null;
        NewsItem[] items = [.. (texts.Items ?? []).OfType<SavedItem>().Where(i => !string.IsNullOrWhiteSpace(i.Title)).Take(MaxItems)
            .Select(i => new NewsItem(i.Glyph is { Length: 1 } ? i.Glyph : null, Clip(i.Title, MaxTitle)!, Clip(i.Text, MaxText) ?? ""))];
        return items.Length == 0 ? null : new(version, title, items);
    }

    private static string? Clip(string? text, int max) =>
        string.IsNullOrWhiteSpace(text) ? null : text.ReplaceLineEndings(" ").Trim() is var line && line.Length > max ? line[..(max - 1)] + "…" : line;

    private static string ReadOwn()
    {
        using var stream = typeof(ReleaseNews).Assembly.GetManifestResourceStream("news.json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
