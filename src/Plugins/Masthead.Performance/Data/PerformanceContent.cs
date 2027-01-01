using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Performance;

/// <summary>Kare hızını okuma izni: var (veya gerekmiyor), istenebilir, oturum yenilenince geçerli olacak.</summary>
public enum FrameAccess { Fine, Ask, SignOut }

/// <summary>Sıcaklık hizmetinin kurulumu: teklif edilmiyor, düğmesi var, onay soruyor, kuruluyor, bilgisayar yeniden başlatılmalı, kurulamadı.</summary>
public enum HeatStep { None, Ask, Confirm, Busy, Restart, Failed }

/// <summary>
/// Okunan değerlerden ada sayfasını ve oyun üstü katmanın satırlarını kurar.
/// <c>isOn</c> eklentinin <c>plugin.json</c> ayarlarını sorar.
/// </summary>
public static class PerformanceContent
{
    public const string ContentId = "main", HeatId = "heat", SensorId = "sensor", AllowAction = "allow-frames",
        HeatAction = "heat-offer", InstallAction = "heat-install", CancelAction = "heat-cancel";

    private const string FrameTimeId = "frametime";

    private const string FpsGlyph = "\uE7FC", GpuGlyph = "\uE7F4", CpuGlyph = "\uE950", MemoryGlyph = "\uE964", FrameGlyph = "\uE916";

    private static IslandIcon Icon => new("\uE9D9");

    /// <summary>Sürücü kurulmadan önceki uyarı; onaylanmadan hiçbir şey inmez.</summary>
    private static IslandContent HeatWarning(bool driver) =>
        new(ContentId, driver ? Texts.Get("sensor.driver") : Texts.Get("sensor.service"), driver ? Texts.Get("sensor.driver.note") : Texts.Get("sensor.service.note"), new("\uE7BA"), PanelOnly: true, Layout: IslandLayout.Detail,
            Actions: [new(InstallAction, Texts.Get("sensor.install")), new(CancelAction, Texts.Get("sensor.cancel"))])
        { LongText = driver ? Texts.Get("sensor.warning") : Texts.Get("sensor.warning.service") };

    /// <returns>Kurulumun sonucu; kullanıcı vazgeçtiyse <c>null</c>.</returns>
    public static IslandContent? HeatResult(HeatStep step, bool installed) => step switch
    {
        HeatStep.Restart => new(SensorId, Texts.Get("sensor.done"), Texts.Get("sensor.restart"), new("\uE7BA")),
        HeatStep.Failed => new(SensorId, Texts.Get("sensor.offer"), Texts.Get("sensor.failed"), new("\uE7BA")),
        _ => installed ? new(SensorId, Texts.Get("sensor.done"), Texts.Get("sensor.done.note"), new("\uE9CA")) : null,
    };

    /// <summary>Katman satırları; değeri olmayan yazılmaz. Boşsa katman gösterilmemeli.</summary>
    /// <param name="graph">Kare süresi çizgisi; sayısı kapalıysa da çizilir.</param>
    public static IReadOnlyList<IslandRow> Overlay(PerformanceReadings? readings, Func<string, bool> isOn, IReadOnlyList<double>? graph = null)
    {
        if (readings is null)
            return [];
        var rows = Rows(readings, isOn, page: false);
        if (graph is null)
            return rows;
        int at = rows.FindIndex(r => r.Id == FrameTimeId);
        if (at >= 0)
            rows[at] = rows[at] with { Graph = graph };
        else
            rows.Insert(rows.TakeWhile(r => r.Id is "fps" or "lows").Count(), new(FrameTimeId, Texts.Get("label.frametime"), "") { Graph = graph });
        return rows;
    }

    /// <param name="readings">Hiçbir şey okunamadıysa <c>null</c>.</param>
    public static IslandContent Page(PerformanceReadings? readings, Func<string, bool> isOn, FrameAccess access = FrameAccess.Fine, HeatStep heat = HeatStep.None, bool driver = true)
    {
        string title = Texts.Get("title");
        if (heat == HeatStep.Confirm)
            return HeatWarning(driver);
        if (readings is null)
            return new(ContentId, title, Texts.Get("page.missing"), Icon, PanelOnly: true);
        var rows = Rows(readings, isOn, page: true);
        if (rows.Count == 0)
            return new(ContentId, title, Texts.Get("page.empty"), Icon, PanelOnly: true);
        if (!isOn("fps"))
            access = FrameAccess.Fine;
        bool showsGpu = rows.Any(r => r.Id is "gpu" or "vram");
        string? text = heat switch
        {
            HeatStep.Busy => Texts.Get("sensor.busy"),
            HeatStep.Restart => Texts.Get("sensor.restart"),
            HeatStep.Failed => Texts.Get("sensor.failed"),
            _ => access == FrameAccess.SignOut ? Texts.Get("fps.signout") : showsGpu ? readings.GpuName : null,
        };
        var actions = new List<IslandAction>(2);
        if (heat is HeatStep.Ask or HeatStep.Failed)
            actions.Add(new(HeatAction, Texts.Get("sensor.offer")));
        if (access == FrameAccess.Ask)
            actions.Add(new(AllowAction, Texts.Get("fps.allow")));
        return new(ContentId, title, text, Icon,
            Actions: actions.Count > 0 ? actions : null, PanelOnly: true, Rows: rows,
            Facts: isOn("cpu-temp") && readings.CpuTemperature is { } cpu
                ? [new IslandFact(ClosedSlot.Cpu, Whole(cpu, 999) + "°", new("\uE9CA"))]
                : null);
    }

    public static IslandContent HeatNotice(HeatAlert alert)
    {
        string? cpu = alert.Cpu is { } c ? Texts.Format("heat.cpu", ("temperature", Celsius(c))) : null;
        string? gpu = alert.Gpu is { } g ? Texts.Format("heat.gpu", ("temperature", Celsius(g))) : null;
        return new(HeatId, Texts.Get("heat.title"), string.Join(" · ", new[] { cpu, gpu }.OfType<string>()), new("\uE7BA"));
    }

    /// <summary>Aynı içerik yeniden yayınlanmasın diye; kayıtların eşitliği listeleri başvuruyla karşılaştırır.</summary>
    public static bool Same(IslandContent? a, IslandContent? b) => a is not null && b is not null && a.LongText == b.LongText
        && a.Title == b.Title && a.Text == b.Text
        && (a.Actions ?? []).SequenceEqual(b.Actions ?? [])
        && (a.Rows ?? []).SequenceEqual(b.Rows ?? [])
        && (a.Facts ?? []).SequenceEqual(b.Facts ?? []);

    private static List<IslandRow> Rows(PerformanceReadings r, Func<string, bool> isOn, bool page)
    {
        var rows = new List<IslandRow>(ContentRules.MaxRows);

        // Sayfadaki kart dardır: ilk iki değer büyük, kalanlar altında küçük yazılır.
        void Add(string id, string label, string glyph, IEnumerable<string?> parts, double? bar = null, string? note = null)
        {
            var values = parts.OfType<string>().ToList();
            if (page && values.Count > 2)
            {
                note = string.Join("  ", values.Skip(2).Append(note).OfType<string>());
                values.RemoveRange(2, values.Count - 2);
            }
            string text = string.Join("  ", values);
            if (text.Length > 0)
                rows.Add(new(id, label, text, page ? bar : null, page ? new(glyph) : null, page ? note : null));
        }

        string? When(string setting, float? value, Func<float, string> format) => value is { } v && isOn(setting) ? format(v) : null;

        string? fps = When("fps", r.Fps, v => r.ShownFps is { } shown ? $"{Frames(v)} → {Frames(shown)}" : Frames(v));
        string? average = When("fps-average", r.AverageFps, v => Texts.Format("average", ("value", Frames(v))));
        // Masaüstünde kare hızı yoktur; sayfa bunu söyler, katman yer kaplamaz.
        if (page && r.HasFps && r.Fps is null && isOn("fps"))
            fps = Texts.Get("nodata");
        Add("fps", "FPS", FpsGlyph, [fps, average]);
        Add("lows", Texts.Get("label.lows"), FpsGlyph,
            [When("lows", r.Low1, Frames), When("lows", r.Low01, v => Texts.Format("low01", ("value", Frames(v))))]);
        Add(FrameTimeId, Texts.Get("label.frametime"), FrameGlyph,
            [When("frametime", r.FrameTime, v => Math.Min(v, 9999).ToString("0.0", Language.Culture) + " ms")]);

        Add("gpu", page ? Texts.Get("label.gpu") : "GPU", GpuGlyph,
            [
                When("gpu-temp", r.GpuTemperature, Celsius),
                When("gpu-usage", r.GpuUsage, Percent),
                When("gpu-power", r.GpuPower, Watts),
                When("gpu-clock", r.GpuClock, Megahertz),
                page ? null : When("gpu-fan", r.FanPercent, v => "fan " + Percent(v)),
            ],
            isOn("gpu-usage") ? r.GpuUsage / 100 : null);
        Add("vram", page ? Texts.Get("label.vram") : "VRAM", MemoryGlyph,
            [When("vram", r.VideoMemory, Gigabytes)],
            note: r.VideoMemory is not null && isOn("vram") ? When("gpu-clock", r.MemoryClock, Megahertz) : null);
        Add("cpu", page ? Texts.Get("label.cpu") : "CPU", CpuGlyph,
            [
                When("cpu-temp", r.CpuTemperature, Celsius),
                When("cpu-usage", r.CpuUsage, Percent),
                When("cpu-power", r.CpuPower, Watts),
                When("cpu-clock", r.CpuClock, Megahertz),
            ],
            isOn("cpu-usage") ? r.CpuUsage / 100 : null);
        Add("ram", page ? Texts.Get("label.ram") : "RAM", MemoryGlyph, [When("ram", r.Ram, Gigabytes)]);
        if (page)
        {
            string? speed = When("gpu-fan", r.FanSpeed, v => Texts.Format("rpm", ("speed", Whole(v, 99_999)))), percent = When("gpu-fan", r.FanPercent, Percent);
            Add("fan", Texts.Get("label.fan"), GpuGlyph, [speed ?? percent], note: speed is null ? null : percent);
        }
        return rows;
    }

    // Sınırlar, bozuk bir değerin satırı 40 harfin üstüne çıkarmaması için.
    private static string Whole(float value, int max) => ((int)MathF.Round(Math.Min(value, max))).ToString(CultureInfo.InvariantCulture);

    internal static string Frames(float value) => Whole(value, 9999);

    internal static string Celsius(float value) => Whole(value, 999) + " °C";

    internal static string Percent(float value) => Texts.Format("percent", ("value", Whole(value, 100)));

    internal static string Watts(float value) => Whole(value, 999) + " W";

    private static string Megahertz(float value) => Whole(value, 9999) + " MHz";

    internal static string Gigabytes(float megabytes) => Math.Min(megabytes / 1024, 9999).ToString("0.0", Language.Culture) + " GB";
}
