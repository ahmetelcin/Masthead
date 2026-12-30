namespace Masthead.GHelper;

/// <summary>Ekran kartına ne sorulacağı. Kapalı ayarın verisi hiç sorulmaz.</summary>
[Flags]
public enum GpuQuery
{
    None = 0,
    Temperature = 1,
    Load = 2,
    Power = 4,
    Clock = 8,
    Memory = 16,
}

/// <param name="Load">Yüzde.</param>
/// <param name="ClockMhz">Grafik saati.</param>
public sealed record GpuStats(int? Load, double? Watts, long? UsedBytes, long? TotalBytes, int? ClockMhz)
{
    public int? MemoryClockMhz { get; init; }
}
