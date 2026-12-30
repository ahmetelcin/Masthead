using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using Masthead.Core.Content;
using Masthead.Core.Modules;

namespace Masthead.Performance;

/// <summary>
/// MSI Afterburner'ın paylaşılan belleğinden FPS, sıcaklık, kullanım ve güç. Bellek yalnızca okunur.
/// Panel, oyun üstü gösterge veya raporlanan bir oyun varken saniyede bir, yoksa seyrek yoklanır.
/// Göstergedeki kare süresi çizgisi RivaTuner'ın belleğinden gelir ve daha sık yenilenir.
/// </summary>
public sealed class PerformanceModule : IIslandModule
{
    private const string MapName = "MAHMSharedMemory", RtssMapName = "RTSSSharedMemoryV2", OverlayId = "readout";

    private static readonly TimeSpan Open = TimeSpan.FromSeconds(1), Watching = TimeSpan.FromSeconds(5), Idle = TimeSpan.FromSeconds(15),
        Drawing = TimeSpan.FromMilliseconds(200);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly HeatWatch _heat = new();
    private readonly FrameLine _line = new();
    private volatile bool _open, _showsHeat;
    private bool _overlay;
    private int? _gpu;
    private string? _fault;
    private readonly string _folder;

    public PerformanceModule()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Masthead", "plugin-data", "performance"))
    {
    }

    /// <param name="folder">Oyun raporlarının saklandığı klasör.</param>
    public PerformanceModule(string folder) => _folder = folder;

    public string Id => "performance";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        IslandContent? shown = null;
        var clock = Stopwatch.StartNew();
        var reporter = new GameReporter(new ReportStore(_folder));
        while (true)
        {
            var readings = Read(context);
            var page = PerformanceContent.Page(readings, context.IsOn);
            if (!PerformanceContent.Same(shown, page))
            {
                shown = page;
                context.Publish(page);
            }
            bool warns = context.IsOn("heat-warning");
            if (warns && _heat.Check(readings?.CpuTemperature, readings?.GpuTemperature, clock.Elapsed) is { } alert)
                context.Notify(PerformanceContent.HeatNotice(alert), TimeSpan.FromSeconds(5));
            bool over = ShowOverlay(context, readings, clock.Elapsed);
            reporter.Step(context, readings, ForegroundProgram, clock.Elapsed, DateTimeOffset.Now);
            var wait = _open || over ? Open : readings is not null && (warns || _showsHeat) ? Watching : Idle;
            // Rapor için oyunun başı kaçmamalı, oyun sürerken de her saniye okunmalı.
            if (context.IsOn("report"))
                wait = reporter.Playing ? Open : wait < Watching ? wait : Watching;
            var next = clock.Elapsed + wait;
            bool woken = false;
            // Sayılar beklenirken yalnızca çizgi akar.
            while (!woken && over && _line.Points is not null && next - clock.Elapsed > Drawing)
            {
                woken = await _wake.WaitAsync(Drawing, ct).ConfigureAwait(false);
                if (!woken)
                    over = ShowOverlay(context, readings, clock.Elapsed);
            }
            if (!woken && next - clock.Elapsed is { Ticks: > 0 } left)
                await _wake.WaitAsync(left, ct).ConfigureAwait(false);
        }
    }

    /// <returns>Gösterge açık; sık yenilenmeli.</returns>
    private bool ShowOverlay(IIslandContext context, PerformanceReadings? readings, TimeSpan now)
    {
        bool shows = context.IsOn("overlay") && readings is not null;
        if (shows && context.IsOn("frametime-graph"))
            _line.Step(ForegroundFrames(), now);
        else
            _line.Clear();
        var rows = shows ? PerformanceContent.Overlay(readings, context.IsOn, _line.Points) : [];
        if (rows.Count > 0)
            context.ShowOverlay(new(OverlayId, rows) { OnlyInGame = context.IsOn("overlay-in-game") });
        else if (_overlay)
            context.HideOverlay(OverlayId);
        return _overlay = rows.Count > 0;
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        _open = open;
        Wake();
        return Task.CompletedTask;
    }

    public Task OnSlotsAsync(IReadOnlyCollection<ClosedSlot> slots, CancellationToken ct)
    {
        _showsHeat = slots.Contains(ClosedSlot.Cpu);
        Wake();
        return Task.CompletedTask;
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <returns>Afterburner çalışmıyorsa <c>null</c>.</returns>
    private PerformanceReadings? Read(IIslandContext context)
    {
        try
        {
            // Her seferinde yeniden açılır: açık tutulursa Afterburner kapandıktan sonra eski bellek okunur.
            using var map = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            var data = new byte[Math.Min(view.Capacity, MahmReader.MaxBytes)];
            view.ReadArray(0, data, 0, data.Length);
            _fault = null;
            if (MahmReader.Parse(data) is not { } snapshot || snapshot.IsStale(DateTimeOffset.UtcNow))
                return null;
            var readings = PerformanceReadings.From(snapshot, _gpu);
            _gpu = readings.Gpu;
            return readings;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Aynı hata her yoklamada yazılmasın.
            if (_fault != e.Message)
                context.Log("Cannot read the MSI Afterburner shared memory", e);
            _fault = e.Message;
            return null;
        }
    }

    /// <returns>Öndeki pencere RivaTuner'ın izlediği bir program değilse <c>null</c>.</returns>
    private static string? ForegroundProgram() => AskRtss<string?>(RtssReader.Program, null);

    /// <returns>Öndeki pencere RivaTuner'ın izlediği bir program değilse boş.</returns>
    private static float[] ForegroundFrames() =>
        AskRtss((read, capacity, process, tick) => RtssReader.FrameTimes(read, capacity, process, tick, FrameGraph.Frames), []);

    private static T AskRtss<T>(Func<Action<long, byte[]>, long, uint, uint, T> ask, T missing)
    {
        try
        {
            _ = GetWindowThreadProcessId(GetForegroundWindow(), out uint process);
            using var map = MemoryMappedFile.OpenExisting(RtssMapName, MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            return ask((at, buffer) => view.ReadArray(at, buffer, 0, buffer.Length), view.Capacity, process, GetTickCount());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Rapordaki ad ve çizgi olmasa da olur.
            return missing;
        }
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    // RivaTuner'ın zamanları bu saatledir; Environment.TickCount uykuda geçen süreyi saymayabilir.
    [DllImport("kernel32.dll")]
    private static extern uint GetTickCount();

    private void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Zaten uyanmak üzere.
        }
    }
}
