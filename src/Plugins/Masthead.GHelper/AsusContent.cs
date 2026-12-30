using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.GHelper;

/// <param name="GpuAsleep">Kart kapalı; ısısı sorulmadı.</param>
/// <param name="CpuFan">Dakikadaki devir.</param>
public sealed record AsusSensors(int? CpuTemperature, int? GpuTemperature, bool GpuAsleep, int? CpuFan, int? GpuFan)
{
    /// <summary>Yalnızca bazı modellerde olan üçüncü fan.</summary>
    public int? MidFan { get; init; }

    /// <summary>Kart uyuyorsa veya sorulmadıysa <c>null</c>.</summary>
    public GpuStats? Gpu { get; init; }
}

public static class AsusContent
{
    public const string ContentId = "power", NextModeAction = "next";

    /// <param name="canSwitch">G-Helper kısayolu dinliyor; yoksa düğme gösterilmez.</param>
    /// <param name="canSelect">Modu doğrudan seçen kısayollar da dinleniyor.</param>
    /// <returns>Gösterecek bir şey yoksa <c>null</c>.</returns>
    public static IslandContent? Build(string? mode, AsusSensors? sensors, bool canSwitch, GHelperConfig? config = null,
        AsusOptions? options = null, bool canSelect = false)
    {
        options ??= new();
        if (!options.ShowMode)
            mode = null;
        var rows = new List<IslandRow>();
        // Isı ve fan aynı satırdadır.
        void Add(string id, string label, string? temperature, int? fan, string glyph)
        {
            if (temperature is not null || fan is not null && options.Fans)
                rows.Add(new(id, label, temperature ?? "", Icon: new(glyph), Note: fan is { } speed && options.Fans ? Texts.Format("fan", ("speed", Speed(speed))) : null));
        }
        Add("cpu", Texts.Get("cpu"), options.CpuTemperature && sensors?.CpuTemperature is { } cpu ? Celsius(cpu) : null, sensors?.CpuFan, "\uE950");
        Add("gpu", Texts.Get("gpu"), sensors is { GpuAsleep: true } && options.Query != GpuQuery.None ? Texts.Get("asleep")
            : options.GpuTemperature && sensors?.GpuTemperature is { } gpu ? Celsius(gpu) : null, sensors?.GpuFan, "\uE7F4");
        if (sensors is { GpuAsleep: false, Gpu: { } stats })
            AddStats(rows, stats, options);
        if (options.Fans && sensors?.MidFan is { } mid)
            rows.Add(new("mid-fan", Texts.Get("fan.mid"), "", Icon: new("\uE9CA"), Note: Texts.Format("fan", ("speed", Speed(mid)))));
        if (options.GpuMode && config is not null && GpuModeName(config) is { } gpuMode)
            rows.Add(new("gpu-mode", Texts.Get("gpu.mode"), gpuMode, Icon: new("\uE7F4")));
        if (options.ChargeLimit && config is not null && Charge(config) is { } charge)
            rows.Add(new("charge", Texts.Get("charge"), charge, Icon: new("\uE83F")));
        if (mode is null && rows.Count == 0)
            return null;

        var actions = new List<IslandAction>();
        if (canSelect && options.ModeButtons)
            actions.AddRange(ModeKeys.All.Select(k => new IslandAction(k.Action, ModeLabel(k.Mode), Selected: config?.Mode == k.Mode)));
        if (canSwitch && options.NextMode)
            actions.Add(new(NextModeAction, Texts.Get("mode.next")));
        var facts = new List<IslandFact>();
        if (mode is not null)
            facts.Add(new(ClosedSlot.Mode, mode, Icon));
        if (options.CpuTemperature && sensors?.CpuTemperature is { } heat)
            facts.Add(new(ClosedSlot.Cpu, string.Create(CultureInfo.InvariantCulture, $"{heat}°"), new("\uE9CA")));
        return new IslandContent(ContentId, mode ?? Texts.Get("title"), mode is null ? null : Texts.Get("mode"), Icon, PanelOnly: true, Rows: rows, Facts: facts,
            Actions: actions.Count > 0 ? actions : null);
    }

    private static void AddStats(List<IslandRow> rows, GpuStats stats, AsusOptions options)
    {
        string? load = options.GpuLoad && stats.Load is { } percent ? Texts.Format("percent", ("value", percent)) : null;
        string? power = options.GpuPower && stats.Watts is { } watts ? Texts.Format("watts", ("value", watts.ToString("0", Language.Culture))) : null;
        if (load is not null || power is not null)
            rows.Add(new("gpu-load", Texts.Get("gpu.load"), string.Join(" · ", new[] { load, power }.OfType<string>()),
                Value: load is null ? null : stats.Load / 100.0, Icon: new("\uE9D9"),
                Note: options.GpuClock && stats.ClockMhz is { } clock ? string.Create(CultureInfo.InvariantCulture, $"{clock} MHz") : null));
        if (options.GpuMemory && stats is { UsedBytes: { } used, TotalBytes: > 0 and var total })
            rows.Add(new("gpu-memory", Texts.Get("gpu.memory"), Texts.Format("memory", ("used", Gigabytes(used)), ("total", Gigabytes(total))),
                Value: (double)used / total, Icon: new("\uE964")));
    }

    public static string? GpuModeName(GHelperConfig config)
    {
        string? name = config.GpuMode switch
        {
            0 => Texts.Get("gpu.eco"),
            1 => Texts.Get("gpu.standard"),
            2 => Texts.Get("gpu.ultimate"),
            _ => null,
        };
        // G-Helper "Optimized"ı yalnızca Eco ve Standard için işaretler.
        return config is { GpuAuto: true, GpuMode: 0 or 1 } ? Texts.Format("gpu.optimized", ("mode", name)) : name;
    }

    private static string? Charge(GHelperConfig config) => config.ChargeFull ? Texts.Get("charge.full")
        : config.ChargeLimit is { } limit ? Texts.Format("percent", ("value", limit)) : null;

    public static IslandContent GpuModeNotice(string mode) => new("gpu-mode", mode, Texts.Get("gpu.mode"), new("\uE7F4"));

    public static IslandContent HeatNotice(int temperature) => new("heat", Texts.Get("heat"), Celsius(temperature), new("\uE9CA"));

    private static string ModeLabel(int mode) => mode switch
    {
        0 => Texts.Get("mode.balanced"),
        1 => Texts.Get("mode.turbo"),
        _ => Texts.Get("mode.silent"),
    };

    private static string Gigabytes(long bytes) => (bytes / (double)(1L << 30)).ToString("0.0", Language.Culture);

    public static IslandContent ModeNotice(string mode) => new("mode", mode, Texts.Get("mode"), Icon);

    private static IslandIcon Icon => new("\uE945");

    private static string Celsius(int value) => string.Create(CultureInfo.InvariantCulture, $"{value} °C");

    private static string Speed(int value) => value == 0 ? Texts.Get("fan.stopped") : Texts.Format("fan.speed", ("count", value));
}
