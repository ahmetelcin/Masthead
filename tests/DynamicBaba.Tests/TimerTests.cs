using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;
using DynamicBaba.Core.Timers;

namespace DynamicBaba.Tests;

public class TimerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 26, 14, 0, 0, TimeSpan.Zero);
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    [Theory]
    [InlineData("20", 1200)]
    [InlineData(" 20 dk ", 1200)]
    [InlineData("20 DAKİKA", null)] // Kültürden bağımsız: İ ile yazılan tanınmaz.
    [InlineData("1:30", 90)]
    [InlineData("90:00", 5400)]
    [InlineData("45 sn", 45)]
    [InlineData("2 sa", 7200)]
    [InlineData("1,5 saat", 5400)]
    [InlineData("1 sa 15 dk", 4500)]
    [InlineData("1sa15", 4500)]
    [InlineData("2 dk 30 sn", 150)]
    [InlineData("0", null)]
    [InlineData("0:00", null)]
    [InlineData("1:75", null)]
    [InlineData("25 sa", null)]
    [InlineData("9999", null)]
    [InlineData("-5", null)]
    [InlineData("çay", null)]
    [InlineData("", null)]
    public void Typed_length_is_understood(string text, int? seconds) =>
        Assert.Equal(seconds, (int?)TimerState.ParseLength(text)?.TotalSeconds);

    [Fact]
    public void Pausing_keeps_the_time_left()
    {
        var paused = TimerState.Start(Min(5), T0).Toggle(T0 + Min(2));
        Assert.True(paused.IsPaused);
        Assert.Equal(Min(3), paused.LeftAt(T0 + Min(60)));
        var resumed = paused.Toggle(T0 + Min(60));
        Assert.False(resumed.IsDone(T0 + Min(62.9)));
        Assert.True(resumed.IsDone(T0 + Min(63)));
    }

    [Fact]
    public void Adding_a_minute_extends_only_a_countdown()
    {
        Assert.Equal(Min(4), TimerState.Start(Min(5), T0).Add(Min(1)).LeftAt(T0 + Min(2)));
        var watch = TimerState.Start(null, T0);
        Assert.Equal(watch, watch.Add(Min(1)));
        Assert.False(watch.IsDone(T0 + TimeSpan.FromDays(3)));
        var longest = TimerState.Start(TimerState.MaxLength, T0);
        Assert.Equal(longest, longest.Add(Min(1)));
    }

    [Fact]
    public void Clock_set_back_does_not_rewind() =>
        Assert.Equal(TimeSpan.Zero, TimerState.Start(Min(5), T0).ElapsedAt(T0 - Min(10)));

    [Fact]
    public void State_survives_a_restart()
    {
        var state = TimerState.Start(Min(5), T0).Toggle(T0 + Min(1)).Toggle(T0 + Min(2));
        Assert.Equal(state, TimerState.Deserialize(state.Serialize()));
        Assert.Equal(TimerState.Start(null, T0), TimerState.Deserialize(TimerState.Start(null, T0).Serialize()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"length\":\"-00:01:00\",\"elapsed\":\"00:00:00\"}")]
    [InlineData("{\"length\":\"9.00:00:00\",\"elapsed\":\"00:00:00\"}")]
    [InlineData("{\"elapsed\":5}")]
    public void Broken_file_is_ignored(string json) => Assert.Null(TimerState.Deserialize(json));

    [Fact]
    public void Closed_island_shows_whole_minutes()
    {
        var timer = TimerState.Start(Min(65), T0);
        string Fact(TimerState s, double at) => TimerContent.Build(s, T0 + Min(at)).Facts![0].Text;
        Assert.Equal("1 sa 5 dk", Fact(timer, 0));
        Assert.Equal("5 dk", Fact(timer, 60.5));
        Assert.Equal("1 dk", Fact(timer, 64.9));
        Assert.Equal("0 dk", Fact(TimerState.Start(null, T0), 0.5));
        Assert.Equal(Min(0.5), TimerContent.NextChange(timer, T0 + Min(0.5)));
        Assert.Equal(Min(1), TimerContent.NextChange(timer, T0));
        Assert.Equal(Min(0.75), TimerContent.NextChange(TimerState.Start(null, T0), T0 + Min(0.25)));
    }

    [Fact]
    public void Running_timer_takes_the_pill_and_the_idle_page_does_not()
    {
        var clock = new ContentKey("clock", "now");
        var m = new IslandStateMachine(new ContentOrder([]), idle: clock);
        m.Publish(clock, new("now", "14:32"));
        m.Publish(TimerContent.Page, TimerContent.Idle);
        m.Publish(new(TimerContent.ModuleId, TimerContent.CustomId), TimerContent.Custom(0, false));
        Assert.Equal(clock, m.Current.Main!.Key);
        m.Publish(TimerContent.Page, TimerContent.Build(TimerState.Start(Min(5), T0), T0));
        Assert.Equal(TimerContent.Page, m.Current.Main!.Key);
    }

    [Fact]
    public void Every_preset_button_has_a_length()
    {
        var presets = TimerContent.Idle.Actions!.Where(a => a.Id != TimerContent.StopwatchAction).Select(a => (a.Label, TimerContent.Preset(a.Id)));
        Assert.All(presets, p => Assert.Equal(p.Label, TimerContent.Describe(p.Item2!.Value)));
        Assert.Null(TimerContent.Preset(TimerContent.StopAction));
        Assert.Equal("1 sa 30 sn", TimerContent.Describe(new(1, 0, 30)));
    }

    [Fact]
    public void Stopwatch_has_no_total()
    {
        var line = TimerContent.Build(TimerState.Start(null, T0), T0 + Min(2.5)).Timeline!;
        Assert.Equal("2:30", line.Label(line.Position));
        Assert.Equal(0.5, line.FractionAt(line.Position), 3);
    }
}
