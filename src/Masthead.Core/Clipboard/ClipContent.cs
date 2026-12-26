using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Clipboard;

/// <summary>Pano geçmişinin sayfası ve üstüne gelinen satırın ikinci menüsü.</summary>
public static class ClipContent
{
    public const string ModuleId = "clipboard", ListId = "history", DetailId = "detail";
    public const string CopyAction = "copy", PinAction = "pin", DeleteAction = "delete", ClearAction = "clear", KeepAction = "keep";
    private const string CopyPrefix = "copy:", PeekPrefix = "peek:";
    /// <summary>Uzun metnin yalnızca başı adaya gider.</summary>
    private const int Preview = 600;

    private static readonly IslandIcon Board = new("\uE77F"), Letter = new("\uE8D2"), Link = new("\uE71B"), Lock = new("\uE72E");

    /// <summary>Gerçek uzunluğu belli etmez.</summary>
    private const string Mask = "••••••••";

    public static ContentKey Page { get; } = new(ModuleId, ListId);

    /// <param name="copied">Az önce adadan yeniden kopyalanan.</param>
    public static IslandContent List(IReadOnlyList<Clip> clips, int? copied, DateTimeOffset now) => clips.Count == 0
        ? new IslandContent(ListId, Texts.Get("clip.title"), Texts.Get("clip.empty"), Board, PanelOnly: true)
        : new IslandContent(ListId, Texts.Get("clip.title"), clips.Count.ToString(CultureInfo.InvariantCulture), Board, PanelOnly: true, Layout: IslandLayout.Inbox,
            Actions: [new(ClearAction, Texts.Get("action.clear"))],
            Rows: [.. clips.Select(c => new IslandRow($"{c.Id}", c.Suspect ? Mask : c.Text is null ? Texts.Get("clip.image") : Start(c.Text),
                c.Id == copied ? Texts.Get("action.copied") : c.Suspect ? Texts.Get("clip.suspect") : c.Pinned ? Texts.Get("clip.pinned") : Phrases.Ago(now - c.At), Icon: Icon(c),
                Action: $"{CopyPrefix}{c.Id}", Peek: $"{PeekPrefix}{c.Id}"))]);

    /// <summary>Üstüne gelinen satır: metnin devamı veya resmin büyüğü.</summary>
    public static IslandContent Detail(Clip clip, bool copied) => clip.Suspect
        ? new(DetailId, Texts.Get("clip.suspectTitle"), Texts.Get("clip.suspectText"), Lock, PanelOnly: true, Layout: IslandLayout.Detail, CompanionOf: Page, OfRow: $"{clip.Id}",
            Actions: [new(KeepAction, Texts.Get("clip.keepThis")), new(DeleteAction, Texts.Get("clip.delete"), new("\uE711"), IconOnly: true)])
        : new(DetailId,
        clip.Image is { } image ? $"{Texts.Get("clip.image")} · {image.Width} × {image.Height}" : Texts.Count("clip.text", clip.Text!.Length),
        clip.Text is null ? null : Start(clip.Text), clip.Image is null ? null : Icon(clip),
        PanelOnly: true, Layout: IslandLayout.Detail, CompanionOf: Page, OfRow: $"{clip.Id}",
        Actions:
        [
            new(CopyAction, copied ? Texts.Get("action.copied") : Texts.Get("action.copy")),
            new(PinAction, clip.Pinned ? Texts.Get("clip.unpin") : Texts.Get("clip.pin"), new("\uE718"), Selected: clip.Pinned, IconOnly: true),
            new(DeleteAction, Texts.Get("clip.delete"), new("\uE711"), IconOnly: true),
        ]);

    public static int? Copied(string action) => Number(action, CopyPrefix);
    public static int? Peeked(string action) => Number(action, PeekPrefix);

    private static IslandIcon Icon(Clip clip) => clip.Suspect ? Lock : clip.Image is { } image ? new(Png: image.Thumb)
        : clip.Text!.Length < 2000 && Uri.TryCreate(clip.Text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? Link : Letter;

    private static string Start(string text)
    {
        var start = text.AsSpan().TrimStart();
        return start[..Math.Min(start.Length, Preview)].ToString();
    }

    private static int? Number(string action, string prefix) => action.StartsWith(prefix, StringComparison.Ordinal)
        && int.TryParse(action.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : null;
}
