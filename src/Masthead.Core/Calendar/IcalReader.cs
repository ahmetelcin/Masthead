using System.Globalization;
using System.Text;
using System.Xml;
using Masthead.Core.Languages;

namespace Masthead.Core.Calendar;

/// <summary>Google, Outlook ve Apple'ın verdiği iCalendar (.ics) dosyası. Yalnızca etkinlikler okunur.</summary>
public sealed class IcalReader
{
    private const int MaxEvents = 50_000, MaxTitle = 200;
    /// <summary>Daha uzunu takvimdeki bir hatadır.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromDays(3660);

    /// <param name="Zone">Bütün gün süren veya saat dilimi yazmayan etkinlikte bu bilgisayarınki.</param>
    private sealed record Entry(string Uid, string Title, string? Place, DateTime Start, TimeSpan Length, bool AllDay, TimeZoneInfo Zone,
        RecurrenceRule? Rule, HashSet<DateTimeOffset> Skipped, DateTimeOffset? Replaces, bool Cancelled);

    private readonly record struct Line(string Name, Dictionary<string, string> Parameters, string Value);

    private readonly List<Entry> _entries = [];
    /// <summary>Tek günü değiştirilmiş veya silinmiş tekrarlar: asıl kural o günü atlar.</summary>
    private readonly HashSet<(string Uid, DateTimeOffset At)> _replaced;

    private IcalReader(IEnumerable<Entry> entries)
    {
        _entries.AddRange(entries);
        _replaced = [.. _entries.Where(e => e.Replaces is not null).Select(e => (e.Uid, e.Replaces!.Value))];
    }

    /// <returns>Metin bir takvim değilse <c>null</c>; ör. yanlış bağlantının web sayfası.</returns>
    public static IcalReader? Parse(string text)
    {
        if (!text.AsSpan().TrimStart("\uFEFF \r\n").StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
            return null;
        var entries = new List<Entry>();
        List<Line>? open = null;
        int inner = 0;
        foreach (string raw in Unfold(text))
        {
            if (Read(raw) is not { } line)
                continue;
            if (line.Name == "BEGIN")
            {
                if (open is not null)
                    inner++; // Etkinliğin içindeki alarm; onun alanları etkinliğin değildir.
                else if (line.Value.Equals("VEVENT", StringComparison.OrdinalIgnoreCase))
                    open = [];
            }
            else if (line.Name == "END" && open is not null)
            {
                if (inner > 0)
                {
                    inner--;
                    continue;
                }
                if (ToEntry(open) is { } entry)
                    entries.Add(entry);
                open = null;
                if (entries.Count >= MaxEvents)
                    break;
            }
            else if (open is not null && inner == 0)
            {
                open.Add(line);
            }
        }
        return new IcalReader(entries);
    }

    /// <summary>Aralığa değen etkinlikler; tekrarlar tek tek açılır.</summary>
    public IEnumerable<CalendarEvent> Between(DateTimeOffset from, DateTimeOffset to)
    {
        foreach (var e in _entries)
        {
            if (e.Cancelled)
                continue;
            IEnumerable<DateTime> starts = [e.Start];
            if (e.Rule is { } rule && e.Replaces is null)
            {
                // Aralıktan önce başlayıp süren etkinlik de görünsün; saat dilimi farkı için bir gün pay.
                var early = TimeZoneInfo.ConvertTime(from, e.Zone).DateTime - e.Length - TimeSpan.FromDays(1);
                var late = TimeZoneInfo.ConvertTime(to, e.Zone).DateTime.AddDays(1);
                starts = rule.Starts(e.Start, early, late, v => Time(v, e.Zone) is { } end ? (v.Length == 8 ? end.Local.AddDays(1).AddTicks(-1) : end.Local) : null);
            }
            foreach (var local in starts)
            {
                var start = ToOffset(local, e.Zone);
                if (e.Replaces is null && (e.Skipped.Contains(start) || _replaced.Contains((e.Uid, start))))
                    continue;
                // Bütün gün süren etkinlik saat değişen günde de gece yarısında biter.
                var end = e.AllDay ? ToOffset(local + e.Length, e.Zone) : start + e.Length;
                if (start < to && (end > from || start == end && start >= from))
                    yield return new CalendarEvent($"{e.Uid}@{start.UtcTicks}", e.Title, start, end, e.AllDay, e.Place);
            }
        }
    }

    private static Entry? ToEntry(List<Line> lines)
    {
        Line? Find(string name) => lines.Exists(l => l.Name == name) ? lines.Find(l => l.Name == name) : null;
        // Takvimin iki ucundaki gün, saat dilimine çevrilince taşar.
        if (Find("DTSTART") is not { } startLine || When(startLine) is not { Local.Year: > 1 and < 9900 } start)
            return null;
        bool allDay = startLine.Value.Length == 8;
        var length = Find("DTEND") is { } endLine && When(endLine) is { } end
                ? allDay ? end.Local - start.Local : ToOffset(end.Local, end.Zone) - ToOffset(start.Local, start.Zone)
            : Find("DURATION") is { } duration ? Duration(duration.Value)
            : allDay ? TimeSpan.FromDays(1) : TimeSpan.Zero;
        var skipped = lines.Where(l => l.Name == "EXDATE")
            .SelectMany(l => l.Value.Split(',').Select(v => When(l with { Value = v }, start.Zone)))
            .Where(t => t is not null).Select(t => ToOffset(t!.Value.Local, t.Value.Zone));
        return new Entry(Find("UID")?.Value ?? $"{startLine.Value} {Find("SUMMARY")?.Value}", Clean(Find("SUMMARY")?.Value) ?? Texts.Get("calendar.untitled"), Clean(Find("LOCATION")?.Value),
            start.Local, length > Longest ? Longest : length > TimeSpan.Zero ? length : TimeSpan.Zero, allDay, start.Zone,
            Find("RRULE") is { } rule ? RecurrenceRule.Parse(rule.Value) : null, [.. skipped],
            Find("RECURRENCE-ID") is { } replaces && When(replaces, start.Zone) is { } at ? ToOffset(at.Local, at.Zone) : null,
            Find("STATUS")?.Value.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase) == true);
    }

    private static (DateTime Local, TimeZoneInfo Zone)? When(Line line, TimeZoneInfo? fallback = null)
    {
        var zone = line.Parameters.TryGetValue("TZID", out string? id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var found) ? found : fallback ?? TimeZoneInfo.Local;
        return Time(line.Value, zone);
    }

    /// <param name="zone">Z ile biten (UTC) saat de bu dilime çevrilir; tekrarlar orada sayılır.</param>
    private static (DateTime Local, TimeZoneInfo Zone)? Time(string value, TimeZoneInfo zone)
    {
        if (DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return (day, zone);
        if (DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.None, out var utc))
            return (TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone), zone);
        return DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local) ? (local, zone) : null;
    }

    private static DateTimeOffset ToOffset(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        // Saat ileri alınırken atlanan bir an: bir saat sonrası geçerlidir.
        if (zone.IsInvalidTime(local))
            local = local.AddHours(1);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    private static TimeSpan Duration(string value)
    {
        try
        {
            // XML'in süre biçimi aynıdır, yalnızca hafta (P2W) yoktur.
            return value.EndsWith('W') && int.TryParse(value.AsSpan(1, value.Length - 2), out int weeks) ? TimeSpan.FromDays(7 * weeks) : XmlConvert.ToTimeSpan(value);
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentOutOfRangeException)
        {
            return TimeSpan.Zero;
        }
    }

    /// <summary>Uzun satırlar, başında boşluk olan devam satırlarına bölünür.</summary>
    private static IEnumerable<string> Unfold(string text)
    {
        var line = new StringBuilder();
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } next)
        {
            if (next is [' ' or '\t', ..])
            {
                line.Append(next, 1, next.Length - 1);
                continue;
            }
            if (line.Length > 0)
                yield return line.ToString();
            line.Clear().Append(next);
        }
        if (line.Length > 0)
            yield return line.ToString();
    }

    /// <summary>AD;PARAMETRE=değer;PARAMETRE="tırnaklı: değer":içerik</summary>
    private static Line? Read(string line)
    {
        bool quoted = false;
        var cuts = new List<int>();
        int colon = -1;
        for (int i = 0; i < line.Length && colon < 0; i++)
        {
            if (line[i] == '"')
                quoted = !quoted;
            else if (!quoted && line[i] == ';')
                cuts.Add(i);
            else if (!quoted && line[i] == ':')
                colon = i;
        }
        if (colon <= 0)
            return null;
        cuts.Add(colon);
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < cuts.Count; i++)
        {
            string part = line[(cuts[i - 1] + 1)..cuts[i]];
            if (part.IndexOf('=', StringComparison.Ordinal) is > 0 and var at)
                parameters[part[..at]] = part[(at + 1)..].Trim('"');
        }
        return new Line(line[..cuts[0]].ToUpperInvariant(), parameters, line[(colon + 1)..].Trim());
    }

    private static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var clean = new StringBuilder();
        for (int i = 0; i < text.Length && clean.Length < MaxTitle; i++)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < text.Length)
                c = text[++i] is 'n' or 'N' ? ' ' : text[i];
            clean.Append(c);
        }
        return clean.ToString().Trim() is { Length: > 0 } result ? result : null;
    }
}
