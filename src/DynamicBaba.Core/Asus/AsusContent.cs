using System.Globalization;
using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.Asus;

/// <param name="GpuAsleep">Kart kapalı; ısısı sorulmadı.</param>
/// <param name="CpuFan">Dakikadaki devir.</param>
public sealed record AsusSensors(int? CpuTemperature, int? GpuTemperature, bool GpuAsleep, int? CpuFan, int? GpuFan);

public static class AsusContent
{
    public const string ContentId = "power", NextModeAction = "next";

    /// <param name="canSwitch">G-Helper kısayolu dinliyor; yoksa düğme gösterilmez.</param>
    /// <returns>Gösterecek bir şey yoksa <c>null</c>.</returns>
    public static IslandContent? Build(string? mode, AsusSensors? sensors, bool canSwitch)
    {
        var rows = new List<IslandRow>();
        if (sensors?.CpuTemperature is { } cpu)
            rows.Add(new("cpu", "İşlemci", Celsius(cpu)));
        if (sensors is { GpuAsleep: true })
            rows.Add(new("gpu", "Ekran kartı", "uykuda"));
        else if (sensors?.GpuTemperature is { } gpu)
            rows.Add(new("gpu", "Ekran kartı", Celsius(gpu)));
        if (sensors?.CpuFan is { } cpuFan)
            rows.Add(new("cpu-fan", "İşlemci fanı", Speed(cpuFan)));
        if (sensors?.GpuFan is { } gpuFan)
            rows.Add(new("gpu-fan", "Ekran kartı fanı", Speed(gpuFan)));
        if (mode is null && rows.Count == 0)
            return null;
        var facts = new List<IslandFact>();
        if (mode is not null)
            facts.Add(new(ClosedSlot.Mode, mode, Icon));
        if (sensors?.CpuTemperature is { } heat)
            facts.Add(new(ClosedSlot.Cpu, string.Create(CultureInfo.InvariantCulture, $"{heat}°"), new("\uE9CA")));
        return new IslandContent(ContentId, mode ?? "Isı ve fanlar", mode is null ? null : "Güç modu", Icon, PanelOnly: true, Rows: rows, Facts: facts,
            Actions: canSwitch ? [new IslandAction(NextModeAction, "Sonraki mod")] : null);
    }

    public static IslandContent ModeNotice(string mode) => new("mode", mode, "Güç modu", Icon);

    private static IslandIcon Icon => new("\uE945");

    private static string Celsius(int value) => string.Create(CultureInfo.InvariantCulture, $"{value} °C");

    private static string Speed(int value) => value == 0 ? "duruyor" : string.Create(CultureInfo.InvariantCulture, $"{value} dev/dk");
}
