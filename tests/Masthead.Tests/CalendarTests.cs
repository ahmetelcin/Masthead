using System.Globalization;
using Masthead.Core.Calendar;
using Masthead.Core.Content;

namespace Masthead.Tests;

public class CalendarTests
{
    private static readonly DateTimeOffset Year = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static CalendarEvent[] Read(string lines, DateTimeOffset? from = null, DateTimeOffset? to = null) =>
        [.. IcalReader.Parse($"BEGIN:VCALENDAR\r\nVERSION:2.0\r\n{lines}\r\nEND:VCALENDAR\r\n")!.Between(from ?? Year, to ?? Year.AddYears(1)).OrderBy(e => e.Start)];

    private static string Event(string lines) => $"BEGIN:VEVENT\r\nUID:a\r\nSUMMARY:Ders\r\n{lines}\r\nEND:VEVENT";

    private static string[] Utc(IEnumerable<CalendarEvent> events) => [.. events.Select(e => e.Start.UtcDateTime.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture))];

    private static string[] Days(string rule, string start = "DTSTART:20260105T090000Z") => [.. Utc(Read(Event($"{start}\r\nDTEND:20260105T100000Z\r\nRRULE:{rule}"))).Select(d => d[..5])];

    [Fact]
    public void Text_is_unfolded_unescaped_and_alarms_are_ignored()
    {
        var e = Assert.Single(Read("BEGIN:VEVENT\r\nUID:x\r\nSUMMARY:Toplan\r\n tı\\, Ada\\nikinci\r\nLOCATION:Oda 3\r\nDTSTART;TZID=\"Europe/Istanbul\":20260310T153000\r\nDURATION:PT45M\r\n"
            + "BEGIN:VALARM\r\nSUMMARY:Alarm\r\nTRIGGER:-PT10M\r\nEND:VALARM\r\nEND:VEVENT"));
        Assert.Equal(("Toplantı, Ada ikinci", "Oda 3", 45.0), (e.Title, e.Place, (e.End - e.Start).TotalMinutes));
        Assert.Equal(["03-10 12:30"], Utc([e]));
    }

    [Fact]
    public void Dates_at_the_ends_of_time_do_not_break_the_calendar()
    {
        string good = Event("DTSTART:20260310T120000Z");
        string[] edges = ["DTSTART:00010101T000000Z", "DTSTART:99991231T235959Z", "DTSTART:20260311T120000Z\r\nDTEND:99991231T235959Z", "DTSTART:20250101T120000Z\r\nDURATION:P999999D"];
        foreach (string edge in edges)
            Assert.Contains("03-10 12:00", Utc(Read($"{good}\r\n{Event(edge).Replace("UID:a", "UID:b", StringComparison.Ordinal)}")));
        Assert.Null(CalendarReminders.Next([new("a", "x", DateTimeOffset.MinValue, DateTimeOffset.MinValue)], Year));
    }

    [Fact]
    public void Web_page_is_not_a_calendar()
    {
        Assert.Null(IcalReader.Parse("<!DOCTYPE html><html></html>"));
        Assert.Empty(Read(Event("DTSTART:bozuk")));
    }

    [Theory]
    [InlineData("FREQ=DAILY;COUNT=3", "01-05,01-06,01-07")]
    [InlineData("FREQ=DAILY;INTERVAL=10;UNTIL=20260125T090000Z", "01-05,01-15,01-25")]
    [InlineData("FREQ=DAILY;UNTIL=20260106", "01-05,01-06")]
    [InlineData("FREQ=WEEKLY;COUNT=5;BYDAY=MO,WE", "01-05,01-07,01-12,01-14,01-19")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU", "01-06,01-11,01-20,01-25")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU;WKST=SU", "01-06,01-18,01-20,02-01")]
    [InlineData("FREQ=MONTHLY;COUNT=3;BYDAY=1MO", "01-05,02-02,03-02")]
    [InlineData("FREQ=MONTHLY;COUNT=2;BYDAY=-1FR", "01-30,02-27")]
    [InlineData("FREQ=MONTHLY;COUNT=2;BYMONTHDAY=-1", "01-31,02-28")]
    [InlineData("FREQ=MONTHLY;COUNT=2;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1", "01-30,02-27")]
    [InlineData("FREQ=YEARLY;BYMONTH=3,5;BYDAY=2SU", "03-08,05-10")]
    public void Repeats_follow_the_rule(string rule, string expected) => Assert.Equal(expected.Split(','), Days(rule));

    [Fact]
    public void Months_without_the_day_are_skipped() =>
        Assert.Equal(["01-31", "03-31", "05-31"], Days("FREQ=MONTHLY;COUNT=3", "DTSTART:20260131T090000Z"));

    [Fact]
    public void Old_series_reach_the_present_and_keep_local_time_over_dst()
    {
        // New York 8 Mart 2026'da saatini ileri alır: 09:00 UTC'de 14:00'ten 13:00'e geçer.
        var found = Read(Event("DTSTART;TZID=America/New_York:20100301T090000\r\nDTEND;TZID=America/New_York:20100301T100000\r\nRRULE:FREQ=DAILY"),
            new(2026, 3, 7, 0, 0, 0, TimeSpan.Zero), new(2026, 3, 10, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(["03-07 14:00", "03-08 13:00", "03-09 13:00"], Utc(found));
    }

    [Fact]
    public void Removed_and_moved_days_leave_the_series()
    {
        var found = Read(Event("DTSTART:20260105T090000Z\r\nDTEND:20260105T100000Z\r\nRRULE:FREQ=DAILY;COUNT=4\r\nEXDATE:20260106T090000Z")
            + "\r\n" + Event("RECURRENCE-ID:20260107T090000Z\r\nDTSTART:20260107T150000Z\r\nDTEND:20260107T160000Z")
            + "\r\n" + Event("RECURRENCE-ID:20260108T090000Z\r\nDTSTART:20260108T090000Z\r\nSTATUS:CANCELLED"));
        Assert.Equal(["01-05 09:00", "01-07 15:00"], Utc(found));
    }

    [Fact]
    public void All_day_events_cover_local_days()
    {
        var e = Assert.Single(Read(Event("DTSTART;VALUE=DATE:20260423\r\nDTEND;VALUE=DATE:20260425")));
        Assert.True(e.AllDay);
        Assert.Equal([false, true, true, false], Enumerable.Range(22, 4).Select(d => e.IsOn(new(2026, 4, d))));
    }

    [Fact]
    public void Broken_rule_shows_the_event_once() => Assert.Single(Read(Event("DTSTART:20260105T090000Z\r\nRRULE:FREQ=SECONDLY")));

    private static DateTimeOffset Local(int day, int hour, int minute = 0) => new(new DateTime(2026, 12, day, hour, minute, 0, DateTimeKind.Local));

    [Fact]
    public void Page_has_six_weeks_and_the_selected_day()
    {
        CalendarEvent[] events = [new("a", "Toplantı", Local(26, 15, 30), Local(26, 16)), new("b", "Tatil", Local(26, 0), Local(27, 0), AllDay: true), new("c", "Gece", Local(25, 23), Local(26, 2))];
        var content = ContentRules.Normalize(CalendarContent.Build(events, new(2026, 12, 1), new(2026, 12, 26), Local(26, 14)))!;
        var c = content.Calendar!;
        Assert.Equal(("Aralık 2026", "Bugün · 26 Aralık Cumartesi", true), (c.Month, c.DayTitle, c.IsCurrent));
        Assert.Equal((42, "30", true), (c.Days.Count, c.Days[0].Label, c.Days[0].Outside));
        Assert.Equal(["Tatil Tüm gün", "Gece …–02:00", "Toplantı 15:30–16:00"], c.Events.Select(e => $"{e.Label} {e.Text}"));
        Assert.Equal(["25", "26"], c.Days.Where(d => d.Marked).Select(d => d.Label));
        Assert.Equal(new DateOnly(2026, 12, 26), CalendarContent.Day(c.Days.Single(d => d.Selected).Id));
        Assert.Equal("15:30 Toplantı", content.Facts!.Single().Text);
    }

    [Fact]
    public void Reminder_comes_once_ten_minutes_before()
    {
        CalendarEvent[] events = [new("a", "Toplantı", Local(26, 15, 30), Local(26, 16), Place: "Oda 3"), new("b", "Tatil", Local(26, 15, 25), Local(27, 0), AllDay: true)];
        Assert.Empty(CalendarReminders.Due(events, new HashSet<string>(), Local(26, 15, 19)));
        Assert.Equal(TimeSpan.FromMinutes(1), CalendarReminders.Next(events, Local(26, 15, 19)));
        var due = Assert.Single(CalendarReminders.Due(events, new HashSet<string>(), Local(26, 15, 20)));
        Assert.Equal("10 dakika sonra · 15:30 · Oda 3", CalendarContent.Soon(due, 1, Local(26, 15, 20)).Text);
        Assert.Empty(CalendarReminders.Due(events, new HashSet<string> { CalendarReminders.Key(due) }, Local(26, 15, 21)));
        Assert.Empty(CalendarReminders.Due(events, new HashSet<string>(), Local(26, 15, 30)));
    }

    [Theory] // 26 Aralık 2026 cumartesi 14:00; takvimde 30 Aralık seçili.
    [InlineData("15:00 toplantı", "Toplantı 30.12 15:00 60")]
    [InlineData("toplantı 15:00-16:30", "Toplantı 30.12 15:00 90")]
    [InlineData("yarın 19:30 maç", "Maç 27.12 19:30 60")]
    [InlineData("Dişçi bugün saat 9", "Dişçi 26.12 09:00 60")]
    [InlineData("istanbul uçuşu 28 aralık 08:15", "İstanbul uçuşu 28.12 08:15 60")]
    [InlineData("3.1 sınav 10:00'da", "Sınav 03.01 10:00 60")]
    [InlineData("gece vardiyası 23:00-01:00", "Gece vardiyası 30.12 23:00 120")]
    [InlineData("SALI 18:00 spor", "Spor 29.12 18:00 60")]
    [InlineData("cumartesi 13:00 kahvaltı", "Kahvaltı 02.01 13:00 60")]
    [InlineData("haftalık cuma toplantısı 11:00", "Haftalık cuma toplantısı 30.12 11:00 60")]
    [InlineData("25:00 film", "25:00 film 30.12 gün")]
    [InlineData("doğum günü 5 mayıs", "Doğum günü 05.05 gün")]
    public void Typed_text_becomes_an_event(string text, string expected)
    {
        var e = EventEntry.Parse(text, new(2026, 12, 30), new(2026, 12, 26, 14, 0, 0), "x")!;
        string time = e.AllDay ? "gün" : string.Create(CultureInfo.InvariantCulture, $"{e.Start:HH:mm} {(e.End - e.Start).TotalMinutes}");
        Assert.Equal(expected, $"{e.Title} {e.Start.ToString("dd.MM", CultureInfo.InvariantCulture)} {time}");
    }

    [Theory]
    [InlineData("15:00")]
    [InlineData("  ")]
    public void Event_needs_a_name(string text) => Assert.Null(EventEntry.Parse(text, new(2026, 12, 30), new(2026, 12, 26), "x"));

    [Fact]
    public void Google_page_is_filled_in()
    {
        var e = new CalendarEvent("x", "Maç & çay", new(2026, 12, 27, 19, 30, 0, TimeSpan.FromHours(3)), new(2026, 12, 27, 20, 30, 0, TimeSpan.FromHours(3)));
        Assert.Equal("https://calendar.google.com/calendar/render?action=TEMPLATE&text=Ma%C3%A7%20%26%20%C3%A7ay&dates=20261227T163000Z/20261227T173000Z", EventEntry.GooglePage(e).AbsoluteUri);
        var day = EventEntry.Parse("tatil", new(2026, 12, 30), new(2026, 12, 26), "x")!;
        Assert.EndsWith("&dates=20261230/20261231", EventEntry.GooglePage(day).AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_own_events_can_be_removed()
    {
        CalendarEvent[] events = [new("a", "Bende", Local(26, 15), Local(26, 16)), new("b", "Google", Local(26, 17), Local(26, 18))];
        var rows = CalendarContent.Build(events, new(2026, 12, 26), new(2026, 12, 26), Local(26, 14), own: new HashSet<string> { "a" }).Calendar!.Events;
        Assert.Equal(["a", null], rows.Select(r => r.Action is null ? null : CalendarContent.Removed(r.Action)));
    }
}
