namespace Masthead.GHelper;

/// <summary>Kullanıcının eklenti ayarları; <c>plugin.json</c> ile aynı kimlikler.</summary>
public sealed record AsusOptions
{
    public static IReadOnlyList<string> Ids { get; } =
    [
        "show-mode", "mode-notice", "mode-buttons", "next-mode",
        "cpu-temp", "gpu-temp", "fans", "heat-warning",
        "gpu-load", "gpu-power", "gpu-clock", "gpu-memory",
        "gpu-mode", "gpu-notice", "charge-limit", "hide-closed",
    ];

    public bool ShowMode { get; init; } = true;
    public bool ModeButtons { get; init; } = true;
    public bool NextMode { get; init; } = true;
    public bool CpuTemperature { get; init; } = true;
    public bool GpuTemperature { get; init; } = true;
    public bool Fans { get; init; } = true;
    public bool GpuLoad { get; init; } = true;
    public bool GpuPower { get; init; } = true;
    public bool GpuClock { get; init; } = true;
    public bool GpuMemory { get; init; } = true;
    public bool GpuMode { get; init; } = true;
    public bool ChargeLimit { get; init; } = true;

    public GpuQuery Query => (GpuTemperature ? GpuQuery.Temperature : 0) | (GpuLoad ? GpuQuery.Load : 0)
        | (GpuPower ? GpuQuery.Power : 0) | (GpuMemory ? GpuQuery.Memory : 0)
        // Saat yalnızca yük satırında yazar.
        | (GpuClock && (GpuLoad || GpuPower) ? GpuQuery.Clock : 0);

    public static AsusOptions From(Func<string, bool> isOn) => new()
    {
        ShowMode = isOn("show-mode"),
        ModeButtons = isOn("mode-buttons"),
        NextMode = isOn("next-mode"),
        CpuTemperature = isOn("cpu-temp"),
        GpuTemperature = isOn("gpu-temp"),
        Fans = isOn("fans"),
        GpuLoad = isOn("gpu-load"),
        GpuPower = isOn("gpu-power"),
        GpuClock = isOn("gpu-clock"),
        GpuMemory = isOn("gpu-memory"),
        GpuMode = isOn("gpu-mode"),
        ChargeLimit = isOn("charge-limit"),
    };
}
