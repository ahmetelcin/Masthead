using DynamicBaba.Core.Content;

namespace DynamicBaba.Tests;

public class TimelineTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Theory]
    [InlineData(1, 5, 15)]
    [InlineData(0, 5, 10)]
    [InlineData(1.5, 4, 16)]
    [InlineData(1, 500, 60)]
    [InlineData(1, -5, 10)]
    public void Advances_from_published_position(double rate, double elapsed, double expected) =>
        Assert.Equal(S(expected), new IslandTimeline(S(60), S(10), rate).PositionAt(S(elapsed)));

    [Fact]
    public void Paused_or_finished_needs_no_timer()
    {
        Assert.Null(new IslandTimeline(S(60), S(10), 0).NextTick(S(1)));
        Assert.Null(new IslandTimeline(S(60), S(10)).NextTick(S(50)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Each_tick_changes_the_label_once(bool countdown)
    {
        var t = new IslandTimeline(S(5.3), S(0.4), Countdown: countdown);
        var elapsed = TimeSpan.Zero;
        var labels = new List<string> { t.Label(t.PositionAt(elapsed)) };
        while (t.NextTick(elapsed) is { } wait)
        {
            elapsed += wait;
            labels.Add(t.Label(t.PositionAt(elapsed)));
        }
        string[] expected = countdown
            ? ["0:05", "0:04", "0:03", "0:02", "0:01", "0:00"]
            : ["0:00", "0:01", "0:02", "0:03", "0:04", "0:05", "0:05"]; // Sonuncusu çubuğu tamamlar.
        Assert.Equal(expected, labels);
    }

    [Theory]
    [InlineData(5, "0:05")]
    [InlineData(754, "12:34")]
    [InlineData(3661, "1:01:01")]
    public void Formats(double seconds, string expected) => Assert.Equal(expected, IslandTimeline.Format(S(seconds)));
}
