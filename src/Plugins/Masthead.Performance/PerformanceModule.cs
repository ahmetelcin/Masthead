using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using Masthead.Core.Content;
using Masthead.Core.Modules;

namespace Masthead.Performance;

/// <summary>
/// FPS, sıcaklık, kullanım ve güç. Değerleri kendisi okur; MSI Afterburner açıksa eksik kalanlar onun paylaşılan belleğinden tamamlanır.
/// Panel veya oyun açıkken saniyede bir okunur, yoksa yalnızca istenen sıcaklık, o da seyrek.
/// </summary>
public sealed class PerformanceModule : IIslandModule
{
    private const string MapName = "MAHMSharedMemory", RtssMapName = "RTSSSharedMemoryV2", OverlayId = "readout";

    private static readonly TimeSpan Open = TimeSpan.FromSeconds(1), Watching = TimeSpan.FromSeconds(5), Missing = TimeSpan.FromSeconds(15),
        Drawing = TimeSpan.FromMilliseconds(200);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly HeatWatch _heat = new();
    private readonly FrameLine _line = new();
    private volatile bool _open, _showsHeat;
    private bool _overlay;
    private int? _gpu;
    private readonly OwnSensors _own = new();
    private readonly FrameTrace _frames = new();
    private readonly FramePermission _permission;
    private string? _game;
    private volatile HeatStep _step;
    private uint? _heatFault;
    private string? _frameFault;
    private bool _hasDriver;
    private IIslandContext? _context;
    /// <summary>Afterburner bulunamadı; bu ana kadar yeniden aranmaz.</summary>
    private TimeSpan _retry;
    private string? _fault;
    private readonly string _folder;

    public PerformanceModule()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Masthead", "plugin-data", "performance"))
    {
    }

    /// <param name="folder">Oyun raporlarının saklandığı klasör.</param>
    public PerformanceModule(string folder) => (_folder, _permission) = (folder, new(folder));

    public string Id => "performance";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        try
        {
            await RunAsync(context, ct).ConfigureAwait(false);
        }
        finally
        {
            _frames.Dispose();
            _own.Dispose();
        }
    }

    private async Task RunAsync(IIslandContext context, CancellationToken ct)
    {
        IslandContent? shown = null;
        PerformanceReadings? readings = null;
        _context = context;
        var clock = Stopwatch.StartNew();
        var reporter = new GameReporter(new ReportStore(_folder));
        _frames.Probe();
        while (true)
        {
            bool warns = context.IsOn("heat-warning"), overlay = context.IsOn("overlay"), report = context.IsOn("report");
            bool playing = FollowGame(context.InGame && (overlay || report), context.GameProcess, context.ScalerProcess);
            bool full = _open || playing || context.InGame && (overlay || warns) || overlay && !context.IsOn("overlay-in-game") || readings is null;
            if (full)
            {
                readings = (await _own.ReadAsync(ct).ConfigureAwait(false) with { HasFps = _frames.IsRunning })
                    .WithFrames(_frames.Read(), _frames.IsRunning && _frames.IsAway, _frames.ReadScaled()).FilledFrom(Read(context, clock.Elapsed));
            }
            else
            {
                _own.Release();
                // Eski ekran kartı sıcaklığı yeni bir uyarı çıkarmasın.
                readings = readings!.WithFrames(null) with { GpuTemperature = null };
                if (warns || _showsHeat)
                    readings = readings with { CpuTemperature = _own.ReadHeat().CpuTemperature ?? Read(context, clock.Elapsed)?.CpuTemperature };
            }
            if (_frames.Fault is { } failed && failed != _frameFault)
                context.Log($"The frame recording couldn't be opened: {failed}");
            _frameFault = _frames.Fault;
            var access = readings.HasFps || !_frames.IsDenied ? FrameAccess.Fine : _permission.IsWaiting ? FrameAccess.SignOut : FrameAccess.Ask;
            if (_own.Heat.Fault is { } fault && fault != _heatFault)
                context.Log($"The temperature service couldn't read the processor: error {fault}");
            _heatFault = _own.Heat.Fault;
            var page = PerformanceContent.Page(readings, context.IsOn, access, OfferHeat(readings, context.IsOn), driver: !_hasDriver);
            if (!PerformanceContent.Same(shown, page))
            {
                shown = page;
                context.Publish(page);
            }
            if (warns && _heat.Check(readings.CpuTemperature, readings.GpuTemperature, clock.Elapsed) is { } alert)
                context.Notify(PerformanceContent.HeatNotice(alert), TimeSpan.FromSeconds(5));
            bool over = ShowOverlay(context, full ? readings : null, clock.Elapsed);
            reporter.Step(context, readings, () => _frames.IsRunning ? _game : ForegroundProgram(), clock.Elapsed, DateTimeOffset.Now);
            var next = clock.Elapsed + (_open || over || playing || reporter.Playing ? Open : Watching);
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

    /// <summary>Hizmet yalnızca sıcaklık başka yoldan okunamıyorsa teklif edilir.</summary>
    private HeatStep OfferHeat(PerformanceReadings readings, Func<string, bool> isOn) =>
        _step != HeatStep.None ? _step
        : readings.CpuTemperature is null && isOn("cpu-temp") && HeatSensor.IsSupported && !HeatSensor.IsInstalled ? HeatStep.Ask : HeatStep.None;

    private async Task InstallHeatAsync(CancellationToken ct)
    {
        _step = HeatStep.Busy;
        Wake();
        try
        {
            _step = await _own.Heat.InstallAsync(_folder, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException)
        {
            _step = HeatStep.Failed;
        }
        if (PerformanceContent.HeatResult(_step, HeatSensor.IsInstalled) is { } result)
            _context?.Notify(result, TimeSpan.FromSeconds(6));
    }

    /// <summary>Öndeki oyunun karelerini dinler. Oyundan kısa süreliğine çıkılınca, oyun çizdikçe bırakmaz.</summary>
    /// <returns>Bir oyun dinleniyor.</returns>
    /// <param name="known">Adanın tanıdığı oyunun süreci; pencerede de oynanıyor olabilir. Yoksa 0.</param>
    /// <param name="scaler">Oyunu büyüten programın süreci. Yoksa 0.</param>
    private bool FollowGame(bool wanted, uint known, uint scaler)
    {
        if (wanted && (GameWindow.Of(known) ?? GameWindow.Find(anywhere: !_frames.IsRunning)) is var (process, name))
        {
            _frames.Watch(process, scaler);
            _game = name;
        }
        else if (!wanted && _frames.IsRunning && _frames.Read() is null)
            _frames.Release();
        else if (!wanted && !_frames.IsRunning)
            _frames.Dispose(); // Kaydı başkası kapattı; kalanı bırakılır.
        return _frames.IsRunning;
    }

    /// <returns>Gösterge açık; sık yenilenmeli.</returns>
    private bool ShowOverlay(IIslandContext context, PerformanceReadings? readings, TimeSpan now)
    {
        bool shows = context.IsOn("overlay") && readings is not null;
        if (shows && context.IsOn("frametime-graph"))
            _line.Step(_frames.IsRunning ? _frames.Times(FrameGraph.Frames) : ForegroundFrames(), now);
        else
            _line.Clear();
        var rows = shows ? PerformanceContent.Overlay(readings, context.IsOn, _line.Points) : [];
        if (rows.Count > 0)
            context.ShowOverlay(new(OverlayId, rows) { OnlyInGame = context.IsOn("overlay-in-game") });
        else if (_overlay)
            context.HideOverlay(OverlayId);
        return _overlay = rows.Count > 0;
    }

    public Task OnSettingsAsync(CancellationToken ct)
    {
        Wake();
        return Task.CompletedTask;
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

    public async Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        switch (actionId)
        {
            case PerformanceContent.AllowAction:
                await _permission.AskAsync(ct).ConfigureAwait(false);
                break;
            case PerformanceContent.HeatAction when _step != HeatStep.Busy:
                _hasDriver = HeatSensor.HasDriver;
                _step = HeatStep.Confirm;
                break;
            case PerformanceContent.CancelAction when _step == HeatStep.Confirm:
                _step = HeatStep.None;
                break;
            case PerformanceContent.InstallAction when _step == HeatStep.Confirm:
                await InstallHeatAsync(ct).ConfigureAwait(false);
                break;
        }
        Wake();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <returns>Afterburner çalışmıyorsa <c>null</c>.</returns>
    private PerformanceReadings? Read(IIslandContext context, TimeSpan now)
    {
        if (now < _retry)
            return null;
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
            _retry = now + Missing;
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
