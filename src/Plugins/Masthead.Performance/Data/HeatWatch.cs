namespace Masthead.Performance;

/// <summary>Sınırı aşan sıcaklıklar; aşmayan <c>null</c>.</summary>
public sealed record HeatAlert(int? Cpu, int? Gpu);

/// <summary>Kısa sıçramalar uyarı vermez; sıcaklık bir süre yüksek kalmalı. Uyarı sık tekrarlanmaz.</summary>
public sealed class HeatWatch
{
    public const int CpuLimit = 95, GpuLimit = 87;

    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(10), Repeat = TimeSpan.FromMinutes(10);

    private Sensor _cpu, _gpu;

    /// <param name="now">Tekdüze artan bir saat.</param>
    public HeatAlert? Check(float? cpu, float? gpu, TimeSpan now)
    {
        int? hotCpu = _cpu.Check(cpu, CpuLimit, now), hotGpu = _gpu.Check(gpu, GpuLimit, now);
        return hotCpu is null && hotGpu is null ? null : new(hotCpu, hotGpu);
    }

    private struct Sensor
    {
        private TimeSpan? _since, _warned;
        private int _readings;

        public int? Check(float? value, int limit, TimeSpan now)
        {
            if (value is not { } degrees || degrees < limit)
            {
                _since = null;
                _readings = 0;
                return null;
            }
            _since ??= now;
            if (++_readings < 3 || now - _since < Hold || now - _warned < Repeat)
                return null;
            _warned = now;
            return (int)MathF.Round(Math.Min(degrees, 999));
        }
    }
}
