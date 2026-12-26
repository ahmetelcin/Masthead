using System.Globalization;
using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.Timers;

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
    public static IslandContent Idle { get; } = new(ContentId, "Zamanlayıcı", Icon: Icon, PanelOnly: true, Layout: IslandLayout.Choices,
        Actions: [.. Minutes.Select(m => new IslandAction($"{MinutesPrefix}{m}", $"{m} dk")), new IslandAction(StopwatchAction, "Kronometre")]);

    /// <param name="attempt">Her gönderişte değişir ki kutu boşalsın.</param>
    /// <param name="failed">Yazılan süre anlaşılmadı.</param>
    public static IslandContent Custom(int attempt, bool failed) => new(CustomId, "", failed ? "Anlayamadım. Örnek: 20, 1:30, 45 sn, 2 sa" : null,
        PanelOnly: true, Layout: IslandLayout.Detail, CompanionOf: Page,
        Reply: new IslandReply(string.Create(CultureInfo.InvariantCulture, $"length{attempt}"), "Kaç dakika? Ör. 20 veya 1:30"));

    public static IslandContent Build(TimerState state, DateTimeOffset now)
    {
        var elapsed = state.ElapsedAt(now);
        var toggle = state.IsPaused ? new IslandAction(ToggleAction, "Sürdür", new("\uE768")) : new IslandAction(ToggleAction, "Duraklat", new("\uE769"));
        var stop = new IslandAction(StopAction, "Bitir", new("\uE71A"));
        double rate = state.IsPaused ? 0 : 1;
        string? note = state.IsPaused ? "Duraklatıldı" : null;
        return state.Length is { } length
            ? new IslandContent(ContentId, "Zamanlayıcı", note ?? Describe(length), Icon, Actions: [toggle, new IslandAction(AddAction, "+1 dk"), stop],
                Timeline: new IslandTimeline(length, elapsed, rate, Countdown: true), Facts: [Fact(length - elapsed, up: true)])
            : new IslandContent(ContentId, "Kronometre", note, Icon, Actions: [toggle, stop],
                Timeline: new IslandTimeline(ContentRules.MaxDuration, elapsed, rate) { Endless = true }, Facts: [Fact(elapsed, up: false)]);
    }

    /// <param name="late">Ada kapalıyken dolmuş.</param>
    public static IslandContent Finished(TimeSpan length, bool late) =>
        new(FinishedId, "Süre doldu", Describe(length) + (late ? " · ada kapalıyken" : ""), new IslandIcon("\uEA8F"));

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
        return new(ClosedSlot.Timer, minutes < 60 ? $"{minutes} dk" : $"{minutes / 60} sa {minutes % 60} dk", Icon);
    }

    public static string Describe(TimeSpan length)
    {
        string[] parts = [Part((int)length.TotalHours, "sa"), Part(length.Minutes, "dk"), Part(length.Seconds, "sn")];
        return string.Join(' ', parts.Where(p => p.Length > 0));
        static string Part(int value, string unit) => value == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"{value} {unit}");
    }
}
