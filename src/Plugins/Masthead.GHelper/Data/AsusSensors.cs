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
