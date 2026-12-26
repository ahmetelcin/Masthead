using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Timers;

/// <summary>Zamanlayıcının sayfası, kapalı adadaki hâli ve bitiş bildirimi.</summary>
public static class TimerContent
{
    public const string ModuleId = "timer", ContentId = "timer", CustomId = "custom", FinishedId = "finished";
    public const string StopwatchAction = "stopwatch", ToggleAction = "toggle", AddAction = "add", StopAction = "stop";
    private const string MinutesPrefix = "min:";
    private static readonly int[] Minutes = [5, 10, 15, 25, 45];

    public static ContentKey Page { get; } = new(ModuleId, ContentId);

    private static readonly IslandIcon Icon = new("\uE916");

    /// <summary>Hiçbir şey çalışmıyorken: seçenekler. Kapalı adada yer kaplamaz.</summary>
    public static IslandContent Idle => new(ContentId, Texts.Get("page.timer"), Icon: Icon, PanelOnly: true, Layout: IslandLayout.Choices,
        Actions: [.. Minutes.Select(m => new IslandAction($"{MinutesPrefix}{m}", Phrases.Minutes(m))), new IslandAction(StopwatchAction, Texts.Get("timer.stopwatch"))]);

    /// <param name="attempt">Her gönderişte değişir ki kutu boşalsın.</param>
    /// <param name="failed">Yazılan süre anlaşılmadı.</param>
    public static IslandContent Custom(int attempt, bool failed) => new(CustomId, "", failed ? Texts.Get("timer.unclear") : null,
        PanelOnly: true, Layout: IslandLayout.Detail, CompanionOf: Page,
        Reply: new IslandReply(string.Create(CultureInfo.InvariantCulture, $"length{attempt}"), Texts.Get("timer.hint")));

    public static IslandContent Build(TimerState state, DateTimeOffset now)
    {
        var elapsed = state.ElapsedAt(now);
        var toggle = state.IsPaused ? new IslandAction(ToggleAction, Texts.Get("timer.resume"), new("\uE768")) : new IslandAction(ToggleAction, Texts.Get("action.pause"), new("\uE769"));
        var stop = new IslandAction(StopAction, Texts.Get("timer.stop"), new("\uE71A"));
        double rate = state.IsPaused ? 0 : 1;
        string? note = state.IsPaused ? Texts.Get("timer.paused") : null;
        return state.Length is { } length
            ? new IslandContent(ContentId, Texts.Get("page.timer"), note ?? Describe(length), Icon, Actions: [toggle, new IslandAction(AddAction, $"+{Phrases.Minutes(1)}"), stop],
                Timeline: new IslandTimeline(length, elapsed, rate, Countdown: true), Facts: [Fact(length - elapsed, up: true)])
            : new IslandContent(ContentId, Texts.Get("timer.stopwatch"), note, Icon, Actions: [toggle, stop],
                Timeline: new IslandTimeline(ContentRules.MaxDuration, elapsed, rate) { Endless = true }, Facts: [Fact(elapsed, up: false)]);
    }

    /// <param name="late">Ada kapalıyken dolmuş.</param>
    public static IslandContent Finished(TimeSpan length, bool late) =>
        new(FinishedId, Texts.Get("timer.finished"), Describe(length) + (late ? " · " + Texts.Get("timer.late") : ""), new IslandIcon("\uEA8F"));

    /// <summary>Kapalı adadaki bilgi dakikada bir değişir; o ana kadar beklenebilir.</summary>
    public static TimeSpan NextChange(TimerState state, DateTimeOffset now)
    {
        long minute = TimeSpan.TicksPerMinute;
        var time = state.LeftAt(now) ?? state.ElapsedAt(now);
        long part = time.Ticks % minute;
        return TimeSpan.FromTicks(state.Length is null ? minute - part : part > 0 ? part : minute);
    }

    /// <returns>Hazır süre düğmesi değilse <c>null</c>.</returns>
    public static TimeSpan? Preset(string actionId) => actionId.StartsWith(MinutesPrefix, StringComparison.Ordinal)
        && int.TryParse(actionId.AsSpan(MinutesPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) ? TimeSpan.FromMinutes(minutes) : null;

    /// <param name="up">Kalan süre: 4:30 kala "5 dk" yazar.</param>
    private static IslandFact Fact(TimeSpan time, bool up)
    {
        int minutes = (int)(up ? Math.Ceiling(time.TotalMinutes) : Math.Floor(time.TotalMinutes));
        return new(ClosedSlot.Timer, Phrases.HoursAndMinutes(minutes), Icon);
    }

    public static string Describe(TimeSpan length)
    {
        int minutes = (int)length.TotalMinutes;
        return string.Join(' ', new[] { minutes == 0 ? null : Phrases.HoursAndMinutes(minutes), length.Seconds == 0 ? null : Texts.Count("time.seconds", length.Seconds) }.OfType<string>());
    }
}
