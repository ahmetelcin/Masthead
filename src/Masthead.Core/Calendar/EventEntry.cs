using System.Globalization;
using System.Text.RegularExpressions;
using Masthead.Core.Languages;

namespace Masthead.Core.Calendar;

/// <summary>Kullanıcının yazdığı kısa metinden etkinlik: "yarın 19:30 maç", "28 aralık doğum günü", "tomorrow 7:30pm match", "december 28 birthday".
/// Arayüzün dili ne olursa olsun iki dil de anlaşılır.</summary>
public static partial class EventEntry
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly TimeSpan DefaultLength = TimeSpan.FromHours(1);

    private static readonly string[] Months = ["ocak", "şubat", "mart", "nisan", "mayıs", "haziran", "temmuz", "ağustos", "eylül", "ekim", "kasım", "aralık"];
    private static readonly string[] EnglishMonths = ["january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"];
    private static readonly string[] Weekdays = ["pazar", "pazartesi", "salı", "çarşamba", "perşembe", "cuma", "cumartesi"];
    private static readonly string[] EnglishWeekdays = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];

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
        title = char.ToUpper(title[0], Language.Culture) + title[1..];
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
        // "7:30 pm" tek sözcük sayılır.
        for (int i = words.Count - 1; i > 0; i--)
        {
            if (Bare().IsMatch(words[i - 1]) && Half().IsMatch(words[i]))
            {
                words[i - 1] += words[i];
                words.RemoveAt(i);
            }
        }
        for (int i = 0; i < words.Count; i++)
        {
            if (Hours().Match(words[i]) is { Success: true } match && Times(match) is { } time)
            {
                words.RemoveAt(i);
                // "from 3pm to 5pm"
                if (time.End is null && i + 1 < words.Count && Is(words[i], "to", "until") && Hours().Match(words[i + 1]) is { Success: true } last && Times(last) is { End: null } until)
                {
                    time.End = until.Start;
                    words.RemoveRange(i, 2);
                }
                DropBefore(words, i, "saat", "at", "from");
                return time;
            }
            if (i > 0 && Is(words[i - 1], "saat", "at") && Number().Match(words[i]) is { Success: true } hour && Number(hour.Groups[1]) is < 24 and var h)
            {
                words.RemoveRange(i - 1, 2);
                return (new TimeOnly(h, 0), null);
            }
        }
        return null;
    }

    private static (TimeOnly Start, TimeOnly? End)? Times(Match match)
    {
        string half = match.Groups[3].Value, endHalf = match.Groups[6].Value;
        if (!match.Groups[4].Success)
            return Time(match, 1, half) is { } only ? (only, null) : null;
        if (Time(match, 4, endHalf) is not { } end)
            return null;
        if (match.Groups[2].Success || half.Length > 0 || endHalf.Length == 0)
            return Time(match, 1, half) is { } start ? (start, end) : null;
        // "3-4pm": ikisi de öğleden sonra; "11-1pm": başı öğleden önce.
        return Time(match, 1, endHalf) is not { } same ? null : same < end ? (same, end) : Time(match, 1, "am") is { } morning ? (morning, end) : null;
    }

    /// <summary>Yalın sayı saat değildir; dakikası veya am/pm'i olmalı.</summary>
    private static TimeOnly? Time(Match match, int group, string half)
    {
        int hour = Number(match.Groups[group]), minute = match.Groups[group + 1].Success ? Number(match.Groups[group + 1]) : 0;
        if (half.Length == 0)
            return match.Groups[group + 1].Success && hour < 24 && minute < 60 ? new TimeOnly(hour, minute) : null;
        return hour is >= 1 and <= 12 && minute < 60 ? new TimeOnly(hour % 12 + (half[0] is 'p' or 'P' ? 12 : 0), minute) : null;
    }

    /// <summary>"at 15:00", "on friday": ada karışmasın.</summary>
    private static void DropBefore(List<string> words, int index, params ReadOnlySpan<string> names)
    {
        if (index > 0 && Is(words[index - 1], names))
            words.RemoveAt(index - 1);
    }

    /// <summary>"28.12", "28.12.2026", "28 aralık" veya "december 28".</summary>
    private static DateOnly? TakeDate(List<string> words, DateOnly today)
    {
        for (int i = 0; i < words.Count; i++)
        {
            if (Numeric().Match(words[i]) is { Success: true } match
                && NumericDate(match, today) is { } date)
            {
                words.RemoveAt(i);
                DropBefore(words, i, "on");
                return date;
            }
            if (i + 1 < words.Count && (NamedDate(words[i], words[i + 1], today) ?? (EnglishMonth(words[i]) is null ? null : NamedDate(words[i + 1], words[i], today))) is { } named)
            {
                words.RemoveRange(i, 2);
                DropBefore(words, i, "on");
                return named;
            }
        }
        return null;
    }

    private static DateOnly? NamedDate(string day, string month, DateOnly today) =>
        Number().Match(day) is { Success: true } number && (Find(Months, month) ?? EnglishMonth(month)) is { } index ? Date(Number(number.Groups[1]), index + 1, null, today) : null;

    /// <summary>"12/28" ayı başa yazan bölgede ay/gündür. Noktalı yazılış her yerde gün.aydır.</summary>
    private static DateOnly? NumericDate(Match match, DateOnly today)
    {
        int first = Number(match.Groups[1]), second = Number(match.Groups[2]);
        int? year = match.Groups[3].Success ? Number(match.Groups[3]) : null;
        bool monthFirst = match.Value.Contains('/', StringComparison.Ordinal) && Language.Culture.DateTimeFormat.ShortDatePattern.StartsWith('M');
        return (monthFirst ? Date(second, first, year, today) : null) ?? Date(first, second, year, today);
    }

    /// <summary>Kısa ay adı da olur: "dec 28".</summary>
    private static int? EnglishMonth(string word) => Find(EnglishMonths, word) ?? Find([.. EnglishMonths.Select(m => m[..3])], word);

    private static int? Find(string[] names, string word) => Array.FindIndex(names, n => Is(word, n)) is >= 0 and var index ? index : null;

    private static DateOnly? TakeNamedDay(List<string> words, DateOnly today, TimeOnly? start, DateTime now)
    {
        // "on friday dinner"
        if (words.Count > 2 && Is(words[0], "on") && Weekday(words[1]) is not null)
            words.RemoveAt(0);
        foreach (int i in words.Count > 1 ? new[] { 0, words.Count - 1 } : [])
        {
            int? ahead = Is(words[i], "bugün", "today", "tonight") ? 0 : Is(words[i], "yarın", "tomorrow") ? 1 : null;
            if (ahead is null && Weekday(words[i]) is { } weekday)
            {
                ahead = (weekday - (int)today.DayOfWeek + 7) % 7;
                if (ahead == 0 && start < TimeOnly.FromDateTime(now))
                    ahead = 7;
            }
            if (ahead is null)
                continue;
            words.RemoveAt(i);
            DropBefore(words, i, "on");
            return today.AddDays(ahead.Value);
        }
        return null;
    }

    /// <summary>İngilizce kısa gün adları yalnızca arayüz İngilizceyken: "sat" Türkçede başka bir sözcüktür.</summary>
    private static int? Weekday(string word) => Find(Weekdays, word) ?? Find(EnglishWeekdays, word)
        ?? (Language.Code == "en" ? Find([.. EnglishWeekdays.Select(d => d[..3])], word) : null);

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

    /// <summary>Büyük I iki dilde başka küçülür.</summary>
    private static bool Is(string word, params ReadOnlySpan<string> names)
    {
        string bare = word.TrimEnd(',');
        return names.Contains(bare.ToLower(Turkish)) || names.Contains(bare.ToLowerInvariant());
    }

    /// <summary>Sonuna ek gelebilir: 15:00'te. Noktalı saat (15.30) gün.ay ile karışmasın diye yalnızca iki noktayla.</summary>
    [GeneratedRegex(@"^(\d{1,2})(?::(\d{2}))?([ap]m)?(?:[-–](\d{1,2})(?::(\d{2}))?([ap]m)?)?(?:['’]\p{L}{1,4})?,?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Hours();

    [GeneratedRegex(@"^\d{1,2}(?::\d{2})?(?:[-–]\d{1,2}(?::\d{2})?)?$")]
    private static partial Regex Bare();

    [GeneratedRegex(@"^[ap]m,?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Half();

    [GeneratedRegex(@"^(\d{1,2})(?:['’]\p{L}{1,4}|st|nd|rd|th)?,?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    [GeneratedRegex(@"^(\d{1,2})[./](\d{1,2})(?:[./](\d{4}))?(?:['’]\p{L}{1,4})?,?$")]
    private static partial Regex Numeric();
}
