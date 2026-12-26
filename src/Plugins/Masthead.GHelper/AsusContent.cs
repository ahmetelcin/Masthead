using System.Globalization;
using Masthead.Core.Content;

namespace Masthead.GHelper;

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
        // Isı ve fan aynı satırdadır.
        void Add(string id, string label, string? temperature, int? fan, string glyph)
        {
            if (temperature is not null || fan is not null)
                rows.Add(new(id, label, temperature ?? "", Icon: new(glyph), Note: fan is { } speed ? Texts.Format("fan", ("speed", Speed(speed))) : null));
        }
        Add("cpu", Texts.Get("cpu"), sensors?.CpuTemperature is { } cpu ? Celsius(cpu) : null, sensors?.CpuFan, "\uE950");
        Add("gpu", Texts.Get("gpu"), sensors is { GpuAsleep: true } ? Texts.Get("asleep")
            : sensors?.GpuTemperature is { } gpu ? Celsius(gpu) : null, sensors?.GpuFan, "\uE7F4");
        if (mode is null && rows.Count == 0)
            return null;
        var facts = new List<IslandFact>();
        if (mode is not null)
            facts.Add(new(ClosedSlot.Mode, mode, Icon));
        if (sensors?.CpuTemperature is { } heat)
            facts.Add(new(ClosedSlot.Cpu, string.Create(CultureInfo.InvariantCulture, $"{heat}°"), new("\uE9CA")));
        return new IslandContent(ContentId, mode ?? Texts.Get("title"), mode is null ? null : Texts.Get("mode"), Icon, PanelOnly: true, Rows: rows, Facts: facts,
            Actions: canSwitch ? [new IslandAction(NextModeAction, Texts.Get("mode.next"))] : null);
    }

    public static IslandContent ModeNotice(string mode) => new("mode", mode, Texts.Get("mode"), Icon);

    private static IslandIcon Icon => new("\uE945");

    private static string Celsius(int value) => string.Create(CultureInfo.InvariantCulture, $"{value} °C");

    private static string Speed(int value) => value == 0 ? Texts.Get("fan.stopped") : Texts.Format("fan.speed", ("count", value));
}
