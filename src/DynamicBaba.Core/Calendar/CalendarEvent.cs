namespace DynamicBaba.Core.Calendar;

/// <param name="Id">Tekrarlayan etkinliğin her günü için ayrıdır.</param>
/// <param name="End">Dahil değildir; bütün gün süren etkinlikte ertesi günün başı.</param>
public sealed record CalendarEvent(string Id, string Title, DateTimeOffset Start, DateTimeOffset End, bool AllDay = false, string? Place = null)
{
    /// <summary>Birkaç gün süren etkinlik her gününde görünür.</summary>
    public bool IsOn(DateOnly day)
    {
        var from = day.ToDateTime(TimeOnly.MinValue);
        var to = from.AddDays(1);
        var (start, end) = (Start.LocalDateTime, End.LocalDateTime);
        return start < to && (end > from || start == end && start >= from);
    }
}

public static class CalendarReminders
{
    public static readonly TimeSpan Before = TimeSpan.FromMinutes(10);

    /// <summary>Başlamasına az kalan ve henüz haber verilmeyenler. Bütün gün süren etkinlik hatırlatılmaz.</summary>
    public static CalendarEvent[] Due(IEnumerable<CalendarEvent> events, IReadOnlySet<string> told, DateTimeOffset now) =>
        [.. events.Where(e => !e.AllDay && e.Start > now && e.Start - now <= Before && !told.Contains(Key(e))).OrderBy(e => e.Start)];

    /// <summary>Adadan eklenen etkinlik sonra Google'dan da gelir; kimliği değişse de bir kez hatırlatılır.</summary>
    public static string Key(CalendarEvent e) => $"{e.Start.UtcTicks} {e.Title}";

    /// <returns>Sıradaki hatırlatmaya kalan süre; yoksa <c>null</c>.</returns>
    public static TimeSpan? Next(IEnumerable<CalendarEvent> events, DateTimeOffset now) =>
        events.Where(e => !e.AllDay && e.Start - Before > now).Select(e => (TimeSpan?)(e.Start - Before - now)).Min();
}
