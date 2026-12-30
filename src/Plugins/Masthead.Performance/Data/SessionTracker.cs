namespace Masthead.Performance;

/// <summary>Biten bir oyunun özeti. Sıcaklık °C, güç W, bellek MB; okunamayan değer <c>null</c>.</summary>
/// <param name="Game">Program dosyasının adı; bilinmiyorsa <c>null</c>.</param>
/// <param name="LowFromAfterburner">Düşük FPS Afterburner'ın %1 düşüğü; değilse okumaların en düşük %1'i.</param>
public sealed record GameReport(string? Game, DateTimeOffset Ended, TimeSpan Duration, float AverageFps, float LowFps, bool LowFromAfterburner,
    float? GpuTemperature, float? CpuTemperature, float? GpuUsage, float? GpuPower, float? VideoMemory);

/// <summary>
/// Kare hızı okunan süreyi bir oyun sayar ve değerlerini biriktirir. Örnekler saklanmaz:
/// bellek kullanımı oyunun uzunluğuna bağlı değildir.
/// </summary>
public sealed class SessionTracker
{
    public static readonly TimeSpan StartAfter = TimeSpan.FromSeconds(10), EndAfter = TimeSpan.FromSeconds(20), MinLength = TimeSpan.FromMinutes(5);

    /// <summary>Yoklama gecikirse (uyku, takılma) tek örnek ortalamayı ele geçirmesin.</summary>
    private static readonly TimeSpan MaxStep = TimeSpan.FromSeconds(5);

    private Session? _session;
    private TimeSpan _last;

    /// <summary>Bir oyun başlıyor veya sürüyor; sık yoklanmalı.</summary>
    public bool Playing => _session is not null;

    public void Reset() => _session = null;

    /// <param name="readings">Afterburner çalışmıyorsa <c>null</c>.</param>
    /// <param name="program">Kare çizen programın dosya adı, biliniyorsa.</param>
    /// <param name="now">Tekdüze artan bir saat.</param>
    /// <returns>Bu okumayla biten ve rapor verecek kadar süren oyun.</returns>
    public GameReport? Step(PerformanceReadings? readings, string? program, TimeSpan now, DateTimeOffset wall)
    {
        var step = now - _last;
        _last = now;
        GameReport? finished = null;
        if (_session is { } old && (readings is null || now - old.Seen >= EndAfter))
        {
            finished = old.Report(wall - (now - old.Seen));
            _session = null;
        }
        if (readings?.Fps is not { } fps)
        {
            // Oyun sayılmadan kesilen kare hızı baştan beklenir.
            if (_session is { Confirmed: false })
                _session = null;
            return finished;
        }
        if (_session is null)
        {
            _session = new(now);
            step = TimeSpan.FromSeconds(1);
        }
        _session.Add(readings, fps, program, step < MaxStep ? step : MaxStep, now);
        return finished;
    }

    private sealed class Session(TimeSpan started)
    {
        private const int MaxFps = 1000, MaxPrograms = 8;

        // Bir FPS'lik dilimlerde okuma sayısı.
        private readonly int[] _histogram = new int[MaxFps + 1];
        private readonly Dictionary<string, int> _programs = new(StringComparer.OrdinalIgnoreCase);
        private int _count;
        private float? _low, _gpuTemperature, _cpuTemperature, _videoMemory;
        private Mean _fps, _usage, _power;

        private readonly TimeSpan _started = started;

        public TimeSpan Seen { get; private set; } = started;
        public bool Confirmed { get; private set; }

        public void Add(PerformanceReadings r, float fps, string? program, TimeSpan step, TimeSpan now)
        {
            Seen = now;
            Confirmed |= now - _started >= StartAfter;
            if (r.IsAway)
                return;
            double weight = step.TotalSeconds;
            fps = Math.Min(fps, MaxFps);
            _fps.Add(fps, weight);
            _histogram[(int)MathF.Round(fps)]++;
            _count++;
            if (r.Low1 is { } low && low <= MaxFps)
                _low = low;
            _gpuTemperature = Max(_gpuTemperature, r.GpuTemperature);
            _cpuTemperature = Max(_cpuTemperature, r.CpuTemperature);
            _videoMemory = Max(_videoMemory, r.VideoMemory);
            if (r.GpuUsage is { } usage)
                _usage.Add(usage, weight);
            if (r.GpuPower is { } power)
                _power.Add(power, weight);
            if (program is not null && (_programs.ContainsKey(program) || _programs.Count < MaxPrograms))
                _programs[program] = _programs.GetValueOrDefault(program) + 1;
        }

        public GameReport? Report(DateTimeOffset ended)
        {
            var duration = Seen - _started;
            if (!Confirmed || duration < MinLength || _fps.Value is not { } average)
                return null;
            // Ortalamadan yüksek bir "%1 düşük" bu oyuna ait olamaz.
            bool own = _low <= average;
            return new(_programs.Count > 0 ? _programs.MaxBy(p => p.Value).Key : null, ended, duration,
                average, own ? _low!.Value : Percentile(), own, _gpuTemperature, _cpuTemperature, _usage.Value, _power.Value, _videoMemory);
        }

        /// <summary>Okumaların en düşük %1'inin üst sınırı (en yakın sıra yöntemi).</summary>
        private float Percentile()
        {
            int rank = (_count + 99) / 100, seen = 0, fps = 0;
            while (fps < MaxFps && (seen += _histogram[fps]) < rank)
                fps++;
            return fps;
        }

        private static float? Max(float? a, float? b) => a is null || b > a ? b ?? a : a;
    }

    private struct Mean
    {
        private double _sum, _weight;

        public readonly float? Value => _weight > 0 ? (float)(_sum / _weight) : null;

        public void Add(float value, double weight)
        {
            _sum += value * weight;
            _weight += weight;
        }
    }
}
