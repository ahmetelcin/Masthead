using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Performance;

/// <summary>Son oyunun sayfası ve oyun bitince çıkan kısa bildirim.</summary>
public static class ReportContent
{
    public const string ContentId = "report", NoticeId = "report-done";

    private const string Glyph = "\uE9F9";

    /// <param name="previous">Aynı oyunun bir önceki raporu; karşılaştırma istenmiyorsa <c>null</c>.</param>
    public static IslandContent Page(GameReport? report, GameReport? previous)
    {
        string title = Texts.Get("report.title");
        if (report is null)
            return new(ContentId, title, Texts.Get("report.none"), new(Glyph), PanelOnly: true);

        var rows = new List<IslandRow>(ContentRules.MaxRows);
        void Add(string id, string label, string? text, string glyph, string? note = null)
        {
            if (text is not null)
                rows.Add(new(id, label, text, Icon: new(glyph), Note: note));
        }

        Add("duration", Texts.Get("report.duration"), Duration(report.Duration), "\uE916");
        Add("average", Texts.Get("report.average"), PerformanceContent.Frames(report.AverageFps), "\uE7FC",
            previous is null ? null : Compare(report.AverageFps, previous.AverageFps));
        Add("low", Texts.Get("report.low"), PerformanceContent.Frames(report.LowFps), "\uE7FC",
            report.LowFromAfterburner ? Texts.Get("report.low.afterburner") : Texts.Get("report.low.readings"));
        Add("gpu-temp", Texts.Get("report.gputemp"), report.GpuTemperature is { } gpu ? PerformanceContent.Celsius(gpu) : null, "\uE7F4");
        Add("cpu-temp", Texts.Get("report.cputemp"), report.CpuTemperature is { } cpu ? PerformanceContent.Celsius(cpu) : null, "\uE950");
        Add("gpu-usage", Texts.Get("report.gpuusage"), report.GpuUsage is { } usage ? PerformanceContent.Percent(usage) : null, "\uE7F4");
        Add("gpu-power", Texts.Get("report.gpupower"), report.GpuPower is { } power ? PerformanceContent.Watts(power) : null, "\uE945");
        Add("vram", Texts.Get("report.vram"), report.VideoMemory is { } memory ? PerformanceContent.Gigabytes(memory) : null, "\uE964");

        string when = report.Ended.ToLocalTime().ToString("g", Language.Culture);
        return new(ContentId, title, Join(report.Game, when), new(Glyph), PanelOnly: true, Rows: rows);
    }

    public static IslandContent Notice(GameReport report) => new(NoticeId, Texts.Get("report.notice.title"),
        Join(report.Game, Duration(report.Duration),
            Texts.Format("report.notice.average", ("value", PerformanceContent.Frames(report.AverageFps))),
            Texts.Format("report.notice.low", ("value", PerformanceContent.Frames(report.LowFps)))),
        new(Glyph));

    private static string Join(params string?[] parts) => string.Join(" · ", parts.OfType<string>());

    private static string Duration(TimeSpan duration)
    {
        int minutes = (int)Math.Clamp(Math.Round(duration.TotalMinutes), 0, 99 * 60);
        return minutes < 60
            ? Texts.Format("report.minutes", ("minutes", minutes))
            : Texts.Format("report.hours", ("hours", minutes / 60), ("minutes", minutes % 60));
    }

    private static string Compare(float now, float before)
    {
        int difference = (int)Math.Clamp(MathF.Round(now) - MathF.Round(before), -9999, 9999);
        return difference == 0
            ? Texts.Get("report.same")
            : Texts.Format("report.difference", ("value", difference.ToString("+0;-0", Language.Culture)));
    }
}
