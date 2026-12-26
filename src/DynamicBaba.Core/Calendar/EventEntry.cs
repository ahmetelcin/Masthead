using System.Globalization;
using System.Text.RegularExpressions;

namespace DynamicBaba.Core.Calendar;

/// <summary>Kullanıcının yazdığı kısa metinden etkinlik: "yarın 19:30 maç", "28 aralık doğum günü", "15:00-16:30 toplantı".</summary>
public static partial class EventEntry
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly TimeSpan DefaultLength = TimeSpan.FromHours(1);

    private static readonly string[] Months = ["ocak", "şubat", "mart", "nisan", "mayıs", "haziran", "temmuz", "ağustos", "eylül", "ekim", "kasım", "aralık"];
    private static readonly string[] Weekdays = ["pazar", "pazartesi", "salı", "çarşamba", "perşembe", "cuma", "cumartesi"];

    /// <param name="day">Metinde gün yazmıyorsa kullanılan, takvimde seçili gün.</param>
    /// <returns>Saat yazmıyorsa bütün gün süren etkinlik; ad kalmıyorsa <c>null</c>.</returns>
    public static CalendarEvent? Parse(string text, DateOnly day, DateTime now, string id)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        var today = DateOnly.FromDateTime(now);
        var time = TakeTime(words);
        // Gün adı ancak başta veya sonda gündür; "Haftalık cuma toplantısı" adın parçasıdır.
        var on = TakeDate(words, today) ?? TakeNamedDay(words, today, time?.Start, now) ?? day;
        if (words.Count == 0)
            return null;
        string title = string.Join(' ', words);
        title = char.ToUpper(title[0], Turkish) + title[1..];
        if (time is not { } hours)
            return new CalendarEvent(id, title, Local(on, TimeOnly.MinValue), Local(on.AddDays(1), TimeOnly.MinValue), AllDay: true);
        var start = on.ToDateTime(hours.Start);
        var end = hours.End is { } until ? on.ToDateTime(until) : start + DefaultLength;
        // 23:00-01:00 ertesi güne geçer.
        return new CalendarEvent(id, title, Local(start), Local(end <= start ? end.AddDays(1) : end));
    }

    /// <summary>Google Takvim'in alanları dolu yeni etkinlik sayfası; kaydetmek kullanıcıya kalır.</summary>
    public static Uri GooglePage(CalendarEvent e)
    {
        string Stamp(DateTimeOffset at) => e.AllDay ? at.LocalDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
            : at.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        return new Uri($"https://calendar.google.com/calendar/render?action=TEMPLATE&text={Uri.EscapeDataString(e.Title)}&dates={Stamp(e.Start)}/{Stamp(e.End)}");
    }

    private static DateTimeOffset Local(DateOnly day, TimeOnly time) => Local(day.ToDateTime(time));

    private static DateTimeOffset Local(DateTime at) => new(DateTime.SpecifyKind(at, DateTimeKind.Local));

    private static (TimeOnly Start, TimeOnly? End)? TakeTime(List<string> words)
    {
        for (int i = 0; i < words.Count; i++)
        {
            if (Hours().Match(words[i]) is { Success: true } match && Time(match, 1) is { } start)
            {
                TimeOnly? end = match.Groups[3].Success ? Time(match, 3) : null;
                words.RemoveAt(i);
                if (i > 0 && Is(words[i - 1], "saat"))
                    words.RemoveAt(i - 1);
                return (start, end);
            }
            if (i > 0 && Is(words[i - 1], "saat") && Number().Match(words[i]) is { Success: true } hour && Number(hour.Groups[1]) is < 24 and var h)
            {
                words.RemoveRange(i - 1, 2);
                return (new TimeOnly(h, 0), null);
            }
        }
        return null;
    }

    private static TimeOnly? Time(Match match, int group) =>
        Number(match.Groups[group]) is < 24 and var hour && Number(match.Groups[group + 1]) is < 60 and var minute ? new TimeOnly(hour, minute) : null;

    /// <summary>"28.12", "28.12.2026" veya "28 aralık".</summary>
    private static DateOnly? TakeDate(List<string> words, DateOnly today)
    {
        for (int i = 0; i < words.Count; i++)
        {
            if (Numeric().Match(words[i]) is { Success: true } match
                && Date(Number(match.Groups[1]), Number(match.Groups[2]), match.Groups[3].Success ? Number(match.Groups[3]) : null, today) is { } date)
            {
                words.RemoveAt(i);
                return date;
            }
            if (i + 1 < words.Count && Number().Match(words[i]) is { Success: true } day && Array.FindIndex(Months, m => Is(words[i + 1], m)) is >= 0 and var month
                && Date(Number(day.Groups[1]), month + 1, null, today) is { } named)
            {
                words.RemoveRange(i, 2);
                return named;
            }
        }
        return null;
    }

    private static DateOnly? TakeNamedDay(List<string> words, DateOnly today, TimeOnly? start, DateTime now)
    {
        foreach (int i in words.Count > 1 ? new[] { 0, words.Count - 1 } : [])
        {
            int? ahead = Is(words[i], "bugün") ? 0 : Is(words[i], "yarın") ? 1 : null;
            if (ahead is null && Array.FindIndex(Weekdays, d => Is(words[i], d)) is >= 0 and var weekday)
            {
                ahead = (weekday - (int)today.DayOfWeek + 7) % 7;
                if (ahead == 0 && start < TimeOnly.FromDateTime(now))
                    ahead = 7;
            }
            if (ahead is null)
                continue;
            words.RemoveAt(i);
            return today.AddDays(ahead.Value);
        }
        return null;
    }

    /// <summary>Yılı yazılmamış geçmiş gün, gelecek yılındır.</summary>
    private static DateOnly? Date(int day, int month, int? year, DateOnly today)
    {
        for (int y = year ?? today.Year; y <= (year ?? today.Year + 1); y++)
        {
            if (month is < 1 or > 12 || y is < 2000 or > 2200 || day < 1 || day > DateTime.DaysInMonth(y, month))
                continue;
            var date = new DateOnly(y, month, day);
            if (year is not null || date >= today)
                return date;
        }
        return null;
    }

    private static int Number(Group group) => int.Parse(group.ValueSpan, CultureInfo.InvariantCulture);

    private static bool Is(string word, string name) => word.TrimEnd(',').ToLower(Turkish) == name;

    /// <summary>Sonuna ek gelebilir: 15:00'te. Noktalı saat (15.30) gün.ay ile karışmasın diye yalnızca iki noktayla.</summary>
    [GeneratedRegex(@"^(\d{1,2}):(\d{2})(?:[-–](\d{1,2}):(\d{2}))?(?:['’]\p{L}{1,4})?,?$")]
    private static partial Regex Hours();

    [GeneratedRegex(@"^(\d{1,2})(?:['’]\p{L}{1,4})?$")]
    private static partial Regex Number();

    [GeneratedRegex(@"^(\d{1,2})[./](\d{1,2})(?:[./](\d{4}))?(?:['’]\p{L}{1,4})?,?$")]
    private static partial Regex Numeric();
}
