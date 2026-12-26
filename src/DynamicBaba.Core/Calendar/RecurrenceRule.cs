using System.Globalization;

namespace DynamicBaba.Core.Calendar;

/// <summary>iCalendar'ın tekrar kuralı (RRULE): her gün, hafta, ay veya yıl. Daha sık tekrarlar desteklenmez.</summary>
internal sealed class RecurrenceRule
{
    private enum Unit { Day, Week, Month, Year }

    /// <summary>Bozuk bir kural sonsuza kadar aranmasın.</summary>
    private const int MaxPeriods = 20_000;

    private Unit _unit;
    private int _interval = 1;
    private int? _count;
    private string? _until;
    private DayOfWeek _weekStart = DayOfWeek.Monday;
    private (int Nth, DayOfWeek Day)[] _days = [];
    private int[] _monthDays = [], _months = [], _positions = [];

    /// <returns>Kural anlaşılmadıysa <c>null</c>.</returns>
    public static RecurrenceRule? Parse(string text)
    {
        var rule = new RecurrenceRule();
        bool known = false;
        foreach (string part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int at = part.IndexOf('=', StringComparison.Ordinal);
            if (at <= 0)
                return null;
            string value = part[(at + 1)..].ToUpperInvariant();
            switch (part[..at].ToUpperInvariant())
            {
                case "FREQ":
                    int unit = Array.IndexOf(["DAILY", "WEEKLY", "MONTHLY", "YEARLY"], value);
                    if (unit < 0)
                        return null;
                    (rule._unit, known) = ((Unit)unit, true);
                    break;
                case "INTERVAL" when int.TryParse(value, out int interval) && interval > 0:
                    rule._interval = interval;
                    break;
                case "COUNT" when int.TryParse(value, out int count):
                    rule._count = count;
                    break;
                case "UNTIL":
                    rule._until = value;
                    break;
                case "WKST" when Day(value) is { } start:
                    rule._weekStart = start;
                    break;
                case "BYDAY":
                    rule._days = [.. value.Split(',').Where(d => d.Length >= 2 && Day(d[^2..]) is not null)
                        .Select(d => (int.TryParse(d[..^2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int nth) ? nth : 0, Day(d[^2..])!.Value))];
                    break;
                case "BYMONTHDAY":
                    rule._monthDays = Numbers(value);
                    break;
                case "BYMONTH":
                    rule._months = Numbers(value);
                    break;
                case "BYSETPOS":
                    rule._positions = Numbers(value);
                    break;
            }
        }
        return known ? rule : null;
    }

    /// <param name="start">İlk etkinliğin kendi saat dilimindeki başlangıcı.</param>
    /// <param name="from">Bundan önceki günler atlanır (ama sayılır).</param>
    /// <param name="until">Kuraldaki bitişi (UNTIL) aynı saat dilimine çevirir.</param>
    public IEnumerable<DateTime> Starts(DateTime start, DateTime from, DateTime to, Func<string, DateTime?> until)
    {
        var last = _until is null ? null : until(_until);
        int seen = 0;
        // Sayılı tekrar baştan sayılmalı; öbürlerinde aradaki yıllar atlanır.
        int first = _count is null ? Math.Max(0, PeriodsTo(start, from) - 1) : 0;
        for (int i = first; i < first + MaxPeriods; i++)
        {
            if (Period(start, i) is not { } period)
                yield break;
            foreach (var day in Pick([.. DaysOf(period, start).Order()]))
            {
                var at = day + start.TimeOfDay;
                if (at < start)
                    continue;
                if (at > last || at >= to || _count is { } count && seen++ >= count)
                    yield break;
                if (at >= from)
                    yield return at;
            }
            if (period >= to)
                yield break;
        }
    }

    private int PeriodsTo(DateTime start, DateTime from) => from <= start ? 0 : _unit switch
    {
        Unit.Day => (int)(from.Date - start.Date).TotalDays,
        Unit.Week => (int)(from.Date - start.Date).TotalDays / 7,
        Unit.Month => (from.Year - start.Year) * 12 + from.Month - start.Month,
        _ => from.Year - start.Year,
    } / _interval;

    /// <returns>Dönemin ilk günü; takvimin sonuna gelindiyse <c>null</c>.</returns>
    private DateTime? Period(DateTime start, int index)
    {
        try
        {
            int step = checked(index * _interval);
            return _unit switch
            {
                Unit.Day => start.Date.AddDays(step),
                Unit.Week => start.Date.AddDays(-((start.DayOfWeek - _weekStart + 7) % 7)).AddDays(step * 7.0),
                Unit.Month => new DateTime(start.Year, start.Month, 1).AddMonths(step),
                _ => new DateTime(start.Year, 1, 1).AddYears(step),
            };
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or OverflowException)
        {
            return null;
        }
    }

    private IEnumerable<DateTime> DaysOf(DateTime period, DateTime start)
    {
        switch (_unit)
        {
            case Unit.Day:
                return InMonths(period) && (_days.Length == 0 || _days.Any(d => d.Day == period.DayOfWeek))
                    && (_monthDays.Length == 0 || MonthDays(period).Contains(period)) ? [period] : [];
            case Unit.Week:
                var wanted = _days.Length == 0 ? [start.DayOfWeek] : _days.Select(d => d.Day).ToHashSet();
                return Enumerable.Range(0, 7).Select(i => period.AddDays(i)).Where(d => wanted.Contains(d.DayOfWeek) && InMonths(d));
            case Unit.Month:
                return InMonths(period) ? DaysInMonth(period, start) : [];
            default:
                var months = _months.Length > 0 ? _months.Where(m => m is >= 1 and <= 12) : [start.Month];
                return months.SelectMany(m => DaysInMonth(new DateTime(period.Year, m, 1), start));
        }
    }

    private bool InMonths(DateTime day) => _months.Length == 0 || _months.Contains(day.Month);

    private IEnumerable<DateTime> DaysInMonth(DateTime month, DateTime start)
    {
        if (_days.Length == 0)
        {
            // Ayın 31'i her ayda yoktur; olmayan ay atlanır.
            return _monthDays.Length > 0 ? MonthDays(month) : start.Day <= DateTime.DaysInMonth(month.Year, month.Month) ? [month.AddDays(start.Day - 1)] : [];
        }
        var days = _days.SelectMany(d => Weekdays(month, d.Nth, d.Day)).Distinct();
        return _monthDays.Length > 0 ? days.Intersect(MonthDays(month)) : days;
    }

    /// <param name="nth">2: ikinci, -1: sonuncu, 0: hepsi.</param>
    private static IEnumerable<DateTime> Weekdays(DateTime month, int nth, DayOfWeek day)
    {
        var all = Enumerable.Range(0, DateTime.DaysInMonth(month.Year, month.Month)).Select(i => month.AddDays(i)).Where(d => d.DayOfWeek == day).ToArray();
        return nth == 0 ? all : At(all, nth);
    }

    private IEnumerable<DateTime> MonthDays(DateTime day)
    {
        int length = DateTime.DaysInMonth(day.Year, day.Month);
        return _monthDays.Select(d => d < 0 ? length + 1 + d : d).Where(d => d >= 1 && d <= length).Distinct().Select(d => new DateTime(day.Year, day.Month, d));
    }

    private IEnumerable<DateTime> Pick(DateTime[] days) => _positions.Length == 0 ? days : _positions.SelectMany(p => At(days, p)).Distinct().Order();

    private static DateTime[] At(DateTime[] days, int position)
    {
        int index = position > 0 ? position - 1 : days.Length + position;
        return index >= 0 && index < days.Length ? [days[index]] : [];
    }

    private static int[] Numbers(string value) =>
        [.. value.Split(',').Select(v => int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ? n : 0).Where(n => n != 0)];

    private static DayOfWeek? Day(string name) => Array.IndexOf(["SU", "MO", "TU", "WE", "TH", "FR", "SA"], name) is >= 0 and var i ? (DayOfWeek)i : null;
}
