using System.Runtime.InteropServices;
using Masthead.GHelper;

namespace Masthead.Performance;

/// <summary>
/// Başka bir program gerekmeden okunan değerler: işlemci ve bellek Windows'tan, ekran kartı NVIDIA sürücüsünden veya Windows'tan,
/// ASUS dizüstülerde işlemci sıcaklığı ve fanlar üreticinin sürücüsünden. Yalnızca okur; okunamayan değer boş kalır.
/// </summary>
internal sealed partial class OwnSensors : IDisposable
{
    private const GpuQuery Everything = GpuQuery.Temperature | GpuQuery.Load | GpuQuery.Power | GpuQuery.Clock | GpuQuery.Memory;
    /// <summary>Kartlar arasında gidip gelmemek için gereken kullanım farkı.</summary>
    private const float Switch = 15;
    /// <summary>Bütün programların kart sayaçlarını toplamak pahalıdır; NVIDIA'nın yükü sürücüden geldiği için o seçiliyken bu kadar okumada bir yapılır.</summary>
    private const int Rarely = 5;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public int Length;
        public uint Load;
        public ulong Total, Free, TotalPage, FreePage, TotalVirtual, FreeVirtual, FreeExtended;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);

    private readonly AsusHardware _asus = new();
    private readonly HeatSensor _heat = new();
    private readonly NvidiaGpu _nvidia = new();
    private PdhQuery? _query, _cards;
    private nint _usage, _speed, _clock, _energy, _engines, _memory;
    private IReadOnlyList<GpuAdapter> _adapters = [];
    private long? _shown;
    private Dictionary<long, float> _load = [], _used = [];
    /// <summary>Kart sayaçları toplanmadan önce kalan okuma.</summary>
    private int _skip;

    /// <summary>Yalnızca işlemci sıcaklığı; ekran kartına dokunmaz.</summary>
    public PerformanceReadings ReadHeat() => new() { CpuTemperature = _asus.ReadCpuTemperature() ?? _heat.Read() };

    public HeatSensor Heat => _heat;

    public async Task<PerformanceReadings> ReadAsync(CancellationToken ct)
    {
        if (_query is null)
        {
            Open();
            // İlk değerler için sayaçlar iki kez toplanmalı.
            _query!.Collect();
            _cards!.Collect();
            await Task.Delay(200, ct).ConfigureAwait(false);
        }
        _query.Collect();
        var memory = new MemoryStatus { Length = Marshal.SizeOf<MemoryStatus>() };
        bool known = GlobalMemoryStatusEx(ref memory);
        var package = _query.Read(_energy).Where(e => e.Name.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase) && e.Value > 0).ToArray();
        var asus = _asus.Read(GpuQuery.None);
        var readings = new PerformanceReadings
        {
            CpuTemperature = asus?.CpuTemperature ?? _heat.Read(),
            CpuUsage = One(_usage) is { } usage ? Math.Min(usage, 100) : null,
            CpuClock = One(_clock) * One(_speed) / 100,
            CpuPower = package.Length > 0 ? (float)package.Sum(e => e.Value) / 1000 : null,
            Ram = known ? (memory.Total - memory.Free) / (1024f * 1024) : null,
        };
        return ReadGpu(readings, asus?.GpuFan);
    }

    private void Open()
    {
        _query = new();
        _usage = _query.Add(@"\Processor Information(_Total)\% Processor Utility");
        _speed = _query.Add(@"\Processor Information(_Total)\% Processor Performance");
        _clock = _query.Add(@"\Processor Information(_Total)\Processor Frequency");
        _energy = _query.Add(@"\Energy Meter(*)\Power");
        _cards = new();
        _skip = 0;
        _engines = _cards.Add(@"\GPU Engine(*)\Utilization Percentage");
        _memory = _cards.Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
        _adapters = WindowsGpus.List();
    }

    private float? One(nint counter) => _query!.Read(counter) is [var (_, value), ..] ? (float)value : null;

    private PerformanceReadings ReadGpu(PerformanceReadings readings, int? asusFan)
    {
        if (--_skip < 0)
        {
            _cards!.Collect();
            (_load, _used, _skip) = (GpuCounters.Usage(_cards.Read(_engines)), GpuCounters.Memory(_cards.Read(_memory)), Rarely - 1);
        }
        var (usage, used) = (_load, _used);
        // Uyuyan kart uyandırılmaz, öteki gösterilir.
        var (asleep, heat, stats) = _adapters.Any(a => a.IsNvidia) ? _nvidia.Read(Everything) : (true, null, null);
        // Eco modunda tamamen kapanan kart da gösterilmez; onu ne kendisi ne Windows'un sayaçları bilir.
        var cards = _adapters.Where(a => !a.IsNvidia || !asleep && (stats is not null || usage.ContainsKey(a.Id))).ToArray();
        if (cards.Length == 0)
            return readings;
        float most = cards.Max(a => usage.GetValueOrDefault(a.Id));
        var busy = cards.Where(a => usage.GetValueOrDefault(a.Id) >= most - Switch).ToArray();
        // Farklar küçükse öncekinde kalınır; ilk seçimde ayrı kart, yoksa belleği en çok kullanılan alınır.
        var card = busy.FirstOrDefault(a => a.Id == _shown)
            ?? busy.OrderByDescending(a => a.IsNvidia).ThenByDescending(a => used.GetValueOrDefault(a.Id)).First();
        _shown = card.Id;
        if (!card.IsNvidia || stats?.Load is null)
            _skip = 0;
        readings = readings with
        {
            GpuName = card.Name,
            GpuUsage = usage.TryGetValue(card.Id, out float load) ? load : null,
            VideoMemory = used.TryGetValue(card.Id, out float megabytes) ? megabytes : null,
        };
        if (!card.IsNvidia || stats is null)
        {
            var (temperature, fan) = WindowsGpus.Read(card);
            return readings with { GpuTemperature = temperature, FanSpeed = fan };
        }
        return readings with
        {
            GpuTemperature = heat,
            GpuUsage = stats.Load ?? readings.GpuUsage,
            GpuPower = (float?)stats.Watts,
            GpuClock = stats.ClockMhz,
            MemoryClock = stats.MemoryClockMhz,
            VideoMemory = stats.UsedBytes / (1024f * 1024) ?? readings.VideoMemory,
            FanSpeed = asusFan is > 0 ? asusFan : null,
        };
    }

    /// <summary>Kimse bakmazken sayaçlar ve kart bırakılır; açık tutmak kartı uyanık bırakabilir.</summary>
    public void Release()
    {
        _query?.Dispose();
        _cards?.Dispose();
        _query = _cards = null;
        _nvidia.Dispose();
    }

    public void Dispose()
    {
        Release();
        _asus.Dispose();
    }
}
