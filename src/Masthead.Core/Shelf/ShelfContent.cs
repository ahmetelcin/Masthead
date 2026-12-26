using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Shelf;

/// <summary>Dosya rafının sayfası ve üstüne gelinen dosyanın ikinci menüsü.</summary>
public static class ShelfContent
{
    public const string ModuleId = "shelf", ListId = "files", DetailId = "file";
    public const string OpenAction = "open", FolderAction = "folder", RemoveAction = "remove", ClearAction = "clear";
    private const string PeekPrefix = "peek:";
    private static readonly IslandIcon Box = new("\uE7B8"), Many = new("\uE8B3"), Folder = new("\uE8B7"), File = new("\uE7C3");

    public static ContentKey Page { get; } = new(ModuleId, ListId);

    /// <param name="dropping">Bir dosya adanın üstünde tutuluyor.</param>
    /// <returns>Raf boşsa ve bir şey bırakılmıyorsa <c>null</c>: sayfa hiç görünmez.</returns>
    public static IslandContent? List(IReadOnlyList<ShelfFile> files, int leftOut, bool dropping)
    {
        if (files.Count == 0)
            return dropping ? new IslandContent(ListId, Texts.Get("shelf.drop"), Texts.Get("shelf.dropText"), Box, PanelOnly: true) : null;
        var rows = files.Select(f => new IslandRow($"{f.Id}", f.Name, f.Size is { } size ? Size(size) : Texts.Get("shelf.folder"), Icon: Icon(f), Peek: $"{PeekPrefix}{f.Id}") { Files = [f.Path] });
        if (files.Count > 1)
            rows = rows.Prepend(new IslandRow("all", Texts.Get("shelf.all"), "", Icon: Many) { Files = [.. files.Select(f => f.Path)] });
        return new IslandContent(ListId, Texts.Get("page.shelf"), dropping ? Texts.Get("shelf.drop") : leftOut > 0 ? $"{files.Count} · {Texts.Count("shelf.leftOut", leftOut)}" : $"{files.Count}", Box,
            PanelOnly: true, Layout: IslandLayout.Inbox, Actions: [new(ClearAction, Texts.Get("shelf.clear"))], Rows: [.. rows]);
    }

    /// <param name="preview">Resmin veya belgenin büyük önizlemesi (PNG).</param>
    public static IslandContent Detail(ShelfFile file, byte[]? preview) => new(DetailId, file.Name, Path.GetDirectoryName(file.Path) ?? file.Path,
        preview is null ? null : new(Png: preview), PanelOnly: true, Layout: IslandLayout.Detail, CompanionOf: Page, OfRow: $"{file.Id}",
        Actions:
        [
            new(OpenAction, Texts.Get("action.open")),
            new(FolderAction, Texts.Get("shelf.show")),
            new(RemoveAction, Texts.Get("shelf.remove"), new("\uE711"), IconOnly: true),
        ]);

    public static int? Peeked(string action) => action.StartsWith(PeekPrefix, StringComparison.Ordinal)
        && int.TryParse(action.AsSpan(PeekPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : null;

    public static string Size(long bytes)
    {
        string[] units = [Texts.Get("shelf.bytes"), "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        for (; value >= 1000 && unit < units.Length - 1; unit++)
            value /= 1024;
        return value.ToString(unit < 2 || value >= 10 ? "0" : "0.#", Language.Culture) + " " + units[unit];
    }

    private static IslandIcon Icon(ShelfFile file) => file.Icon is { } png ? new(Png: png) : file.Size is null ? Folder : File;
}
