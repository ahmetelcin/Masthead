using System.Globalization;
using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.Clipboard;

/// <summary>Pano geçmişinin sayfası ve üstüne gelinen satırın ikinci menüsü.</summary>
public static class ClipContent
{
    public const string ModuleId = "clipboard", ListId = "history", DetailId = "detail";
    public const string CopyAction = "copy", PinAction = "pin", DeleteAction = "delete", ClearAction = "clear";
    private const string CopyPrefix = "copy:", PeekPrefix = "peek:";
    /// <summary>Uzun metnin yalnızca başı adaya gider.</summary>
    private const int Preview = 600;

    private static readonly IslandIcon Board = new("\uE77F"), Letter = new("\uE8D2"), Link = new("\uE71B");

    public static ContentKey Page { get; } = new(ModuleId, ListId);

    /// <param name="copied">Az önce adadan yeniden kopyalanan.</param>
    public static IslandContent List(IReadOnlyList<Clip> clips, int? copied, DateTimeOffset now) => clips.Count == 0
        ? new IslandContent(ListId, "Pano", "Kopyaladıkların burada görünür.", Board, PanelOnly: true)
        : new IslandContent(ListId, "Pano", clips.Count.ToString(CultureInfo.InvariantCulture), Board, PanelOnly: true, Layout: IslandLayout.Inbox,
            Actions: [new(ClearAction, "Temizle")],
            Rows: [.. clips.Select(c => new IslandRow($"{c.Id}", c.Text is null ? "Resim" : Start(c.Text),
                c.Id == copied ? "Kopyalandı" : c.Pinned ? "Sabit" : Ago(now - c.At), Icon: Icon(c),
                Action: $"{CopyPrefix}{c.Id}", Peek: $"{PeekPrefix}{c.Id}"))]);

    /// <summary>Üstüne gelinen satır: metnin devamı veya resmin büyüğü.</summary>
    public static IslandContent Detail(Clip clip, bool copied) => new(DetailId,
        clip.Image is { } image ? $"Resim · {image.Width} × {image.Height}" : string.Create(CultureInfo.GetCultureInfo("tr-TR"), $"Metin · {clip.Text!.Length:N0} karakter"),
        clip.Text is null ? null : Start(clip.Text), clip.Image is null ? null : Icon(clip),
        PanelOnly: true, Layout: IslandLayout.Detail, CompanionOf: Page, OfRow: $"{clip.Id}",
        Actions:
        [
            new(CopyAction, copied ? "Kopyalandı" : "Kopyala"),
            new(PinAction, clip.Pinned ? "Sabitlemeyi kaldır" : "Sabitle", new("\uE718"), Selected: clip.Pinned, IconOnly: true),
            new(DeleteAction, "Geçmişten sil", new("\uE711"), IconOnly: true),
        ]);

    public static int? Copied(string action) => Number(action, CopyPrefix);
    public static int? Peeked(string action) => Number(action, PeekPrefix);

    private static IslandIcon Icon(Clip clip) => clip.Image is { } image ? new(Png: image.Thumb)
        : clip.Text!.Length < 2000 && Uri.TryCreate(clip.Text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? Link : Letter;

    private static string Start(string text)
    {
        var start = text.AsSpan().TrimStart();
        return start[..Math.Min(start.Length, Preview)].ToString();
    }

    private static string Ago(TimeSpan age) => age.TotalMinutes < 1 ? "şimdi"
        : age.TotalHours < 1 ? $"{(int)age.TotalMinutes} dk"
        : age.TotalDays < 1 ? $"{(int)age.TotalHours} sa" : $"{(int)age.TotalDays} gün";

    private static int? Number(string action, string prefix) => action.StartsWith(prefix, StringComparison.Ordinal)
        && int.TryParse(action.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : null;
}
