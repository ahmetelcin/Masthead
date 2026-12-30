using Masthead.Core.Content;

namespace Masthead.Epic;

/// <summary>Süren ve biten indirmeler. Epic ne kadar indiğini dosyalarına yazmaz, bu yüzden yüzde yoktur.</summary>
public sealed class EpicDownloads(DateTimeOffset started)
{
    public const string PageId = "progress", OpenAction = "downloads";
    private static readonly IslandIcon Glyph = new("\uE896");

    private readonly HashSet<(string, DateTimeOffset)> _seen = [];

    /// <returns>Açılıştan beri biten ve daha önce verilmemiş işler.</returns>
    public IReadOnlyList<(string Key, bool Updated)> New(IReadOnlyList<(string Key, bool Updated, DateTimeOffset At)> finished) =>
        [.. finished.Where(f => f.At >= started && _seen.Add((f.Key, f.At))).Select(f => (f.Key, f.Updated))];

    /// <param name="names">İnen oyunlardan adı bilinenler.</param>
    public static IslandContent? Content(int count, IReadOnlyList<string> names, IslandIcon? icon, IslandAction? after) => count == 0 ? null
        : new IslandContent(PageId, names.Count switch { 0 => "Epic Games", _ => string.Join(", ", names) }, Texts.Get("download.active"), icon ?? Glyph,
            Actions: after is null ? [new(OpenAction, Texts.Get("download.open"))] : [new(OpenAction, Texts.Get("download.open")), after]);

    public static IslandContent Finished(string name, bool updated, IslandIcon? icon) =>
        new("finished", name, updated ? Texts.Get("download.updated") : Texts.Get("download.installed"), icon ?? Glyph);
}
