using Masthead.Core.Calendar;

namespace Masthead.Tests;

public class GoogleCalendarTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 28, 19, 30, 0, TimeSpan.FromHours(3));

    [Fact]
    public void Events_are_read_and_only_marked_ones_are_ours()
    {
        var (events, next) = GoogleCalendar.Read("""
            {"nextPageToken":"p2","items":[
             {"id":"a","status":"confirmed","summary":"Maç","location":"Salon","start":{"dateTime":"2026-12-28T19:30:00+03:00"},"end":{"dateTime":"2026-12-28T20:30:00+03:00"},"extendedProperties":{"private":{"masthead":"1"}}},
             {"id":"b","start":{"date":"2026-12-28"},"end":{"date":"2026-12-29"},"extendedProperties":{"private":{"baska":"1"}}},
             {"id":"c","status":"cancelled","start":{"date":"2026-12-28"},"end":{"date":"2026-12-29"}},
             {"id":"d","eventType":"workingLocation","summary":"Ev","start":{"date":"2026-12-28"},"end":{"date":"2026-12-29"}},
             {"id":"e","summary":"Bozuk","start":{"dateTime":"dün"},"end":{}}, null, 5]}
            """);
        Assert.Equal("p2", next);
        Assert.Equal([true, false], events.Select(e => e.Ours));
        Assert.Equal(new CalendarEvent("google:a", "Maç", Start, Start.AddHours(1), Place: "Salon"), events[0].Event);
        Assert.Equal(("Adsız etkinlik", true), (events[1].Event.Title, events[1].Event.AllDay));
        Assert.True(events[1].Event.IsOn(new DateOnly(2026, 12, 28)));
        Assert.False(events[1].Event.IsOn(new DateOnly(2026, 12, 29)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"items":5}""")]
    public void Unexpected_answer_has_no_events(string json) => Assert.Empty(GoogleCalendar.Read(json).Events);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Added_event_reads_back_the_same(bool allDay)
    {
        var day = new DateTimeOffset(new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Local));
        var e = allDay ? new CalendarEvent("x", "Doğum \"günü\"", day, new DateTimeOffset(day.LocalDateTime.AddDays(1)), AllDay: true) : new CalendarEvent("x", "Maç", Start, Start.AddHours(1));
        var read = Assert.Single(GoogleCalendar.Read($$"""{"items":[{{GoogleCalendar.AddBody(e, "abc")}}]}""").Events);
        Assert.True(read.Ours);
        Assert.Equal(GoogleCalendar.Added(e, "abc"), read.Event);
        Assert.Equal("abc", GoogleCalendar.GoogleId(read.Event.Id));
        Assert.Null(GoogleCalendar.GoogleId("abc"));
    }

    [Fact]
    public void Queries_are_escaped_and_in_utc()
    {
        Assert.Contains("&timeMin=2026-12-28T16:30:00Z&timeMax=2026-12-28T17:30:00Z", GoogleCalendar.ListQuery(Start, Start.AddHours(1), null), StringComparison.Ordinal);
        Assert.EndsWith("&pageToken=a%2Fb%3D", GoogleCalendar.ListQuery(Start, Start, "a/b="), StringComparison.Ordinal);
        string query = GoogleCalendar.SignInQuery("id", "http://127.0.0.1:5/", "s", "c");
        Assert.Contains("&redirect_uri=http%3A%2F%2F127.0.0.1%3A5%2F&scope=https%3A%2F%2Fwww.googleapis.com%2Fauth%2Fcalendar.events.owned&", query, StringComparison.Ordinal);
    }
}
