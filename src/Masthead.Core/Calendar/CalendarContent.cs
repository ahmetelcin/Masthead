using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Calendar;

/// <summary>Takvim sayfası, kapalı adadaki sıradaki etkinlik ve başlamadan önceki hap.</summary>
public static class CalendarContent
{
    public const string ModuleId = "calendar", ContentId = "month";
    public const string PreviousAction = "previous", NextAction = "next", TodayAction = "today";
    /// <summary>Yazılanı Google Takvim'e ekleyen yanıt; giriş yapılmamışsa adaya ekler ve Google'ın sayfasını açar.</summary>
    public const string GoogleReply = "google";
    /// <summary>Altı hafta: her ay sığar, sayfanın boyu değişmez.</summary>
    public const int GridDays = 42;
    private const string DayPrefix = "day:", RemovePrefix = "remove:";
    private const string DayFormat = "yyyy-MM-dd";

    private static readonly IslandIcon Icon = new("\uE787");

    public static ContentKey Page { get; } = new(ModuleId, ContentId);

    /// <summary>Ayın görünen ilk günü; hafta pazartesi başlar.</summary>
    public static DateOnly GridStart(DateOnly month)
    {
        var first = new DateOnly(month.Year, month.Month, 1);
        return first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
    }

    /// <param name="shown">Görünen ayın içinden bir gün.</param>
    /// <param name="empty">Seçili günde etkinlik yokken yazan.</param>
    /// <param name="own">Adadan eklenmiş, silinebilen etkinliklerin kimlikleri.</param>
    /// <param name="attempt">Artınca yazı kutusu yenilenir ve yazılanın neden eklenmediğini söyler.</param>
    /// <param name="problem">Yazı kutusunda örnek yerine görünen sorun.</param>
    public static IslandContent Build(IReadOnlyCollection<CalendarEvent> events, DateOnly shown, DateOnly selected, DateTimeOffset now, string? empty = null,
        IReadOnlySet<string>? own = null, int attempt = 0, string? problem = null)
    {
        var today = DateOnly.FromDateTime(now.LocalDateTime);
        var start = GridStart(shown);
        var days = Enumerable.Range(0, GridDays).Select(i => start.AddDays(i)).Select(d => new IslandDay(DayPrefix + d.ToString(DayFormat, CultureInfo.InvariantCulture),
            d.Day.ToString(CultureInfo.InvariantCulture), d.ToString(Texts.Get("date.day"), Language.Culture), d.Month != shown.Month, d == today, d == selected, events.Any(e => e.IsOn(d))));
        var rows = events.Where(e => e.IsOn(selected)).OrderByDescending(e => e.AllDay).ThenBy(e => e.Start).ThenBy(e => e.Title, StringComparer.Ordinal)
            .Select((e, i) => new IslandRow($"{i}", e.Title, Hours(e, selected), Note: e.Place, Action: own?.Contains(e.Id) == true ? RemovePrefix + e.Id : null));
        var next = events.Where(e => !e.AllDay && e.Start > now && DateOnly.FromDateTime(e.Start.LocalDateTime) == today).MinBy(e => e.Start);
        return new IslandContent(ContentId, Texts.Get("page.calendar"), Icon: Icon, PanelOnly: true, Layout: IslandLayout.Calendar,
            Facts: next is null ? null : [new(ClosedSlot.Event, $"{Time(next.Start)} {next.Title}", Icon)])
        {
            Reply = new IslandReply($"add{attempt}", problem ?? (attempt == 0 ? Texts.Get("calendar.hint") : Texts.Get("calendar.hintName"))),
            Calendar = new IslandCalendar(shown.ToString(Texts.Get("date.month"), Language.Culture), [.. days], (selected == today ? Texts.Get("date.today") + " · " : "") + selected.ToString(Texts.Get("date.day"), Language.Culture), [.. rows], empty ?? Texts.Get("calendar.none"))
            {
                IsCurrent = (shown.Year, shown.Month) == (today.Year, today.Month) && selected == today,
            },
        };
    }

    public static IslandContent Soon(CalendarEvent e, int number, DateTimeOffset now)
    {
        int minutes = Math.Max(1, (int)Math.Ceiling((e.Start - now).TotalMinutes));
        return new IslandContent(string.Create(CultureInfo.InvariantCulture, $"soon{number}"), e.Title, $"{Texts.Count("calendar.soon", minutes)} · {Time(e.Start)}" + (e.Place is null ? "" : $" · {e.Place}"), Icon);
    }

    /// <summary>Google'a yapılamayan ekleme veya silme.</summary>
    public static IslandContent Failed(string title, string text, int number) =>
        new(string.Create(CultureInfo.InvariantCulture, $"failed{number}"), title, text, Icon);

    /// <returns>Gün düğmesi değilse <c>null</c>.</returns>
    public static DateOnly? Day(string action) => action.StartsWith(DayPrefix, StringComparison.Ordinal)
        && DateOnly.TryParseExact(action.AsSpan(DayPrefix.Length), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    /// <returns>Silinecek etkinliğin kimliği; silme düğmesi değilse <c>null</c>.</returns>
    public static string? Removed(string action) => action.StartsWith(RemovePrefix, StringComparison.Ordinal) ? action[RemovePrefix.Length..] : null;

    /// <summary>Başka günden süren veya ertesi güne geçen etkinliğin o gündeki saatleri.</summary>
    private static string Hours(CalendarEvent e, DateOnly day)
    {
        if (e.AllDay)
            return Texts.Get("calendar.allDay");
        bool before = DateOnly.FromDateTime(e.Start.LocalDateTime) < day;
        bool after = e.End.LocalDateTime > day.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return e.Start == e.End ? Time(e.Start) : before && after ? Texts.Get("calendar.allDay") : $"{(before ? "…" : Time(e.Start))}–{(after ? "…" : Time(e.End))}";
    }

    private static string Time(DateTimeOffset at) => at.LocalDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);
}
