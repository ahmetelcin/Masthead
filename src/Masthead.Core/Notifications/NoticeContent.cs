using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Notifications;

/// <summary>Bildirimlerin haptaki, sayfadaki ve ikinci menüdeki görünümü.</summary>
public static class NoticeContent
{
    public const string InboxId = "inbox", DetailId = "detail";
    public const string OpenAction = "open", CopyAction = "copy", MuteAction = "mute", DismissAction = "dismiss", ClearAction = "clear";
    private const string OpenPrefix = "open:", PeekPrefix = "peek:", ButtonPrefix = "app:", ReplyPrefix = "reply:", ButtonsPrefix = "buttons-";
    private static string HiddenText => Texts.Get("notice.new");
    /// <summary>Windows da bir bildirimde en fazla bu kadarına izin verir.</summary>
    public const int MaxButtons = 5;

    private static readonly IslandIcon Bell = new("\uEA8F");

    /// <summary>Hap; üstüne gelinince aynı içerik düğmeleriyle açılır.</summary>
    public static IslandContent Pill(NoticeBurst burst, NoticeSettings settings)
    {
        var latest = burst.Latest;
        int count = burst.Notices.Count;
        string title = settings.HideText ? latest.App.Name : Title(latest);
        string text = settings.HideText ? HiddenText : latest.Text;
        if (count > 1)
            (title, text) = ($"{latest.App.Name} · {Texts.Count("notice.fresh", count)}", settings.HideText ? Texts.Count("notice.count", count) : Join(latest));
        return new IslandContent(burst.ContentId, title, text.Length == 0 ? null : text, latest.Icon ?? Bell,
            Actions: [.. Actions(latest, settings, muted: false), .. Fits(latest) ? AppButtons(latest) : []]);
    }

    /// <summary>Uygulamanın düğmeleri kısaysa <b>Aç</b> ile aynı satıra sığar, ikinci menü gerekmez.</summary>
    private static bool Fits(AppNotice notice) => Code(notice) is null && AppButtons(notice).Sum(b => b.Label.Length + 4) <= 26;

    /// <summary>Uygulamanın sığmayan düğmeleri, açık bildirimin altındaki ikinci menüde.</summary>
    public static IslandContent? Buttons(NoticeBurst burst, ContentKey notice, NoticeSettings settings)
    {
        var buttons = Fits(burst.Latest) ? [] : AppButtons(burst.Latest);
        var reply = Reply(burst.Latest, settings);
        return buttons.Length == 0 && reply is null ? null : new IslandContent(ButtonsId(burst.ContentId), "",
            Actions: buttons, PanelOnly: true, Layout: IslandLayout.Detail, CompanionOf: notice, Reply: reply);
    }

    /// <summary>Kutunun kimliği bildirimi taşır: yazı, arada gelen başka mesaja gitmez.</summary>
    private static IslandReply? Reply(AppNotice notice, NoticeSettings settings) =>
        notice.Reply is null || settings.HideText ? null // Kime yazıldığı görünmüyor.
            : new IslandReply($"{ReplyPrefix}{notice.Id}", notice.Reply.Length > 0 ? notice.Reply : Texts.Get("notice.reply"));

    public static uint? Replied(string replyId) => Number(replyId, ReplyPrefix);

    /// <returns>Gösterilecek bildirim yoksa <c>null</c>.</returns>
    public static IslandContent? Inbox(IReadOnlyList<AppNotice> notices, NoticeSettings settings, DateTimeOffset now) => notices.Count == 0 ? null
        : new IslandContent(InboxId, Texts.Get("page.notifications"), notices.Count.ToString(CultureInfo.InvariantCulture), Bell, PanelOnly: true,
            Layout: IslandLayout.Inbox, Actions: [new(ClearAction, Texts.Get("action.clear"))],
            Rows: [.. notices.Take(ContentRules.MaxRows).Select(n => new IslandRow($"{n.Id}",
                settings.HideText ? n.App.Name : Title(n), Phrases.Ago(now - n.At), Icon: n.Icon ?? Bell,
                Note: settings.HideText ? HiddenText : n.Text, Action: $"{OpenPrefix}{n.Id}", Peek: $"{PeekPrefix}{n.Id}"))]);

    /// <summary>Üstüne gelinen satırın tamamı.</summary>
    public static IslandContent Detail(AppNotice notice, ContentKey inbox, NoticeSettings settings, bool muted, bool copied = false) =>
        new(DetailId, settings.HideText ? notice.App.Name : Title(notice), settings.HideText ? HiddenText : notice.Text.Length == 0 ? null : notice.Text,
            PanelOnly: true, Layout: IslandLayout.Detail, CompanionOf: inbox,
            Actions: [.. Actions(notice, settings, muted, copied), .. AppButtons(notice)],
            Reply: Reply(notice, settings), OfRow: $"{notice.Id}");

    /// <summary>Bir bildirimin ikinci menüsünün kimliği.</summary>
    public static string ButtonsId(string notice) => ButtonsPrefix + notice;

    /// <summary>İkinci menünün ait olduğu bildirim; başka içerikte kimliğin kendisi.</summary>
    public static string NoticeOf(string contentId) =>
        contentId.StartsWith(ButtonsPrefix, StringComparison.Ordinal) ? contentId[ButtonsPrefix.Length..] : contentId;

    public static uint? Opened(string action) => Number(action, OpenPrefix);
    public static uint? Peeked(string action) => Number(action, PeekPrefix);
    public static int? Button(string action) => (int?)Number(action, ButtonPrefix);

    /// <summary>Panoya gidecek yazı: kod varsa yalnızca kod.</summary>
    public static string Copied(AppNotice notice) => Code(notice) ?? (notice.Text.Length > 0 ? notice.Text : notice.Title);

    /// <summary>Doğrulama kodu kopyalanıyor; pano geçmişlerine girmemeli.</summary>
    public static bool CopiesCode(AppNotice notice) => Code(notice) is not null;

    private static string? Code(AppNotice notice) => OneTimeCode.Find($"{notice.Title} {notice.Text}");

    private static IslandAction[] Actions(AppNotice notice, NoticeSettings settings, bool muted, bool copied = false)
    {
        var result = new List<IslandAction>(4);
        if (notice.CanOpen)
            result.Add(new(OpenAction, Texts.Get("action.open")));
        if (!settings.HideText)
        {
            // Kod varsa asıl istenen odur, adıyla görünür; yoksa kopyalama küçük bir simgedir.
            result.Add(Code(notice) is { } code ? new(CopyAction, copied ? Texts.Get("action.copied") : Texts.Format("notice.copyCode", ("code", code)))
                : new(CopyAction, copied ? Texts.Get("action.copied") : Texts.Get("action.copy"), new(copied ? "\uE73E" : "\uE8C8"), IconOnly: true));
        }
        result.Add(new(MuteAction, muted ? Texts.Get("notice.unmute") : Texts.Get("notice.mute"), new("\uE7ED"), Selected: muted, IconOnly: true));
        result.Add(new(DismissAction, Texts.Get("notice.delete"), new("\uE711"), IconOnly: true));
        return [.. result];
    }

    private static IslandAction[] AppButtons(AppNotice notice) =>
        [.. (notice.Buttons ?? []).Take(MaxButtons).Select((label, i) => new IslandAction($"{ButtonPrefix}{i}", label))];

    private static string Title(AppNotice notice) => notice.Title.Length > 0 ? notice.Title : notice.App.Name;

    private static string Join(AppNotice notice) => notice.Text.Length == 0 ? notice.Title
        : notice.Title.Length == 0 ? notice.Text : $"{notice.Title}: {notice.Text}";

    private static uint? Number(string action, string prefix) => action.StartsWith(prefix, StringComparison.Ordinal)
        && uint.TryParse(action.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uint id) ? id : null;
}
