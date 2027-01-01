namespace Masthead.Performance;

/// <summary>Gösterilecek değerler; okunamayan <c>null</c>. Sıcaklık °C, bellek MB, saat MHz, güç W.</summary>
public sealed record PerformanceReadings
{
    // Kaynak kimlikleri Afterburner'ın MAHMSharedMemory.h dosyasındandır.
    private const uint GpuTemperatureId = 0x00, FanPercentId = 0x10, FanSpeedId = 0x11, CoreClockId = 0x20, MemoryClockId = 0x22,
        GpuUsageId = 0x30, VideoMemoryId = 0x31, FramerateId = 0x50, FrameTimeId = 0x51, AverageId = 0x53, Low1Id = 0x55, Low01Id = 0x56,
        GpuPowerId = 0x61, CpuTemperatureId = 0x80, CpuUsageId = 0x90, RamId = 0x91, CpuClockId = 0xA0, CpuPowerId = 0x100;
    private const uint Total = uint.MaxValue;
    /// <summary>Kartlar arasında gidip gelmemek için gereken kullanım farkı.</summary>
    private const float Switch = 15;
    /// <summary>Ekrana giden kareler oyununkinden en az bu kadar çoksa kare üretiliyordur.</summary>
    private const float Generated = 1.15f;

    public int? Gpu { get; init; }
    public string? GpuName { get; init; }
    public float? GpuTemperature { get; init; }
    public float? GpuUsage { get; init; }
    public float? GpuPower { get; init; }
    public float? GpuClock { get; init; }
    public float? MemoryClock { get; init; }
    public float? VideoMemory { get; init; }
    public float? FanPercent { get; init; }
    public float? FanSpeed { get; init; }
    public float? CpuTemperature { get; init; }
    public float? CpuUsage { get; init; }
    public float? CpuPower { get; init; }
    public float? CpuClock { get; init; }
    public float? Ram { get; init; }
    /// <summary>Kare hızı izleniyor; masaüstünde değeri yoktur.</summary>
    public bool HasFps { get; init; }
    public float? Fps { get; init; }
    /// <summary>Kare üreten programla (ör. Lossless Scaling) ekrana giden kare hızı; üretmiyorsa <c>null</c>.</summary>
    public float? ShownFps { get; init; }
    /// <summary>Oyun çiziyor ama önde değil; hızı oyunun ortalamasına katılmaz.</summary>
    public bool IsAway { get; init; }
    public float? AverageFps { get; init; }
    public float? Low1 { get; init; }
    public float? Low01 { get; init; }
    public float? FrameTime { get; init; }

    /// <summary>
    /// Boş değerleri ötekinden tamamlar. Kare hızının değerleri karışmaz, hepsi tek kaynaktan gelir;
    /// ekran kartınınkiler yalnızca ikisi de aynı kartı gösteriyorsa alınır.
    /// </summary>
    public PerformanceReadings FilledFrom(PerformanceReadings? other)
    {
        if (other is null)
            return this;
        var card = GpuName is null || other.GpuName is null || GpuName.Equals(other.GpuName, StringComparison.OrdinalIgnoreCase) ? other : new();
        var frames = Fps is null ? other : this;
        return this with
        {
            GpuName = GpuName ?? card.GpuName,
            GpuTemperature = GpuTemperature ?? card.GpuTemperature,
            GpuUsage = GpuUsage ?? card.GpuUsage,
            GpuPower = GpuPower ?? card.GpuPower,
            GpuClock = GpuClock ?? card.GpuClock,
            MemoryClock = MemoryClock ?? card.MemoryClock,
            VideoMemory = VideoMemory ?? card.VideoMemory,
            FanPercent = FanPercent ?? card.FanPercent,
            FanSpeed = FanSpeed ?? card.FanSpeed,
            CpuTemperature = CpuTemperature ?? other.CpuTemperature,
            CpuUsage = CpuUsage ?? other.CpuUsage,
            CpuPower = CpuPower ?? other.CpuPower,
            CpuClock = CpuClock ?? other.CpuClock,
            Ram = Ram ?? other.Ram,
            HasFps = HasFps || other.HasFps,
            Fps = frames.Fps,
            ShownFps = frames.ShownFps,
            IsAway = frames.IsAway,
            AverageFps = frames.AverageFps,
            Low1 = frames.Low1,
            Low01 = frames.Low01,
            FrameTime = frames.FrameTime,
        };
    }

    /// <param name="scaled">Oyunu büyüten programın kare hızı.</param>
    public PerformanceReadings WithFrames(FrameRates? rates, bool away = false, float? scaled = null) => this with
    {
        // Kare üretmeyen büyütücü de oyunla aynı hızda çizer; yakın değer ikinci kez yazılmaz.
        Fps = rates?.Fps, ShownFps = scaled > rates?.Fps * Generated ? scaled : null, AverageFps = rates?.Average, Low1 = rates?.Low1, Low01 = rates?.Low01, FrameTime = rates?.FrameTime,
        IsAway = away && rates is not null,
    };

    /// <param name="previousGpu">Bir önceki okumada seçilen kart.</param>
    public static PerformanceReadings From(MahmSnapshot snapshot, int? previousGpu)
    {
        var entries = snapshot.Entries;

        float? Find(uint source, uint? gpu = null) =>
            entries.FirstOrDefault(e => e.Source == source && (gpu is null || e.Gpu == gpu) && e.Value is not null) is { } e ? Converted(e) : null;

        float? Cpu(uint source, Func<IEnumerable<float>, float> combine)
        {
            if (Find(source, Total) is { } total)
                return total;
            var cores = entries.Where(e => e.Source == source && e.Gpu != Total && e.Value is not null).Select(Converted).ToArray();
            return cores.Length > 0 ? combine(cores) : null;
        }

        static float? Positive(float? value) => value > 0 ? value : null;

        uint? gpu = ActiveGpu(entries, previousGpu);
        float? OfGpu(uint source) => gpu is null ? null : Find(source, gpu);

        return new PerformanceReadings
        {
            Gpu = (int?)gpu,
            GpuName = gpu is { } index && index < snapshot.Gpus.Count && snapshot.Gpus[(int)index].Length > 0 ? snapshot.Gpus[(int)index] : null,
            GpuTemperature = OfGpu(GpuTemperatureId),
            GpuUsage = OfGpu(GpuUsageId),
            GpuPower = OfGpu(GpuPowerId),
            GpuClock = OfGpu(CoreClockId),
            MemoryClock = OfGpu(MemoryClockId),
            VideoMemory = OfGpu(VideoMemoryId),
            FanPercent = OfGpu(FanPercentId),
            FanSpeed = OfGpu(FanSpeedId),
            CpuTemperature = Cpu(CpuTemperatureId, Enumerable.Max),
            CpuUsage = Cpu(CpuUsageId, Enumerable.Average),
            CpuPower = Cpu(CpuPowerId, Enumerable.Max),
            CpuClock = Cpu(CpuClockId, Enumerable.Max),
            Ram = Find(RamId),
            HasFps = entries.Any(e => e.Source == FramerateId),
            Fps = Positive(Find(FramerateId)),
            AverageFps = Positive(Find(AverageId)),
            Low1 = Positive(Find(Low1Id)),
            Low01 = Positive(Find(Low01Id)),
            FrameTime = Positive(Find(FrameTimeId)),
        };
    }

    /// <summary>En çok kullanılan kart; farklar küçükse öncekinde kalınır, ilk seçimde sıcaklığı okunan (ayrı) kart alınır.</summary>
    private static uint? ActiveGpu(IReadOnlyList<MahmEntry> entries, int? previous)
    {
        var gpus = entries.Where(e => e.Source is GpuTemperatureId or GpuUsageId && e.Gpu != Total)
            .GroupBy(e => e.Gpu)
            .Select(g => (Index: g.Key,
                Usage: g.FirstOrDefault(e => e.Source == GpuUsageId)?.Value ?? 0,
                HasTemperature: g.Any(e => e.Source == GpuTemperatureId && e.Value is not null)))
            .ToArray();
        if (gpus.Length == 0)
            return null;
        float most = gpus.Max(g => g.Usage);
        var busy = gpus.Where(g => g.Usage >= most - Switch).ToArray();
        if (busy.Any(g => g.Index == previous))
            return (uint)previous!.Value;
        return busy.OrderByDescending(g => g.HasTemperature).ThenByDescending(g => g.Usage).ThenBy(g => g.Index).First().Index;
    }

    private static float Converted(MahmEntry entry) => entry.Unit.EndsWith('F') ? (entry.Value!.Value - 32) * 5 / 9 : entry.Value!.Value;
}
