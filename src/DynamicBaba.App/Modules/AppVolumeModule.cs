using System.Runtime.InteropServices;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Audio;
using DynamicBaba.Core.Modules;

namespace DynamicBaba.App.Modules;

/// <summary>Uygulamaların ayrı ayrı sesi. Yalnızca panel açıkken okunur.</summary>
public sealed class AppVolumeModule : IIslandModule
{
    public const string ModuleId = "apps";

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly SemaphoreSlim _gate = new(1, 1), _wake = new(0, 1);
    private readonly AudioSessions _sessions = new();
    private IIslandContext? _context;
    private IReadOnlyList<AppVolume> _apps = [];
    private volatile bool _open;

    public string Id => ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        while (true)
        {
            await RunAsync(null, ct);
            await _wake.WaitAsync(_open ? Interval : Timeout.InfiniteTimeSpan, ct);
        }
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        _open = open;
        if (open && _wake.CurrentCount == 0)
            _wake.Release();
        return Task.CompletedTask;
    }

    public Task OnSliderAsync(string contentId, string sliderId, double value, CancellationToken ct) =>
        RunAsync(() => _sessions.SetLevel(sliderId, value), ct);

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) =>
        AppVolumeContent.MutedApp(actionId) is { } app && _apps.FirstOrDefault(a => a.Id == app) is { } now
            ? RunAsync(() => _sessions.SetMuted(app, !now.Muted), ct) : Task.CompletedTask;

    /// <summary>Varsa değişikliği uygular, sonra listeyi yeniden okur.</summary>
    private async Task RunAsync(Action? change, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            change?.Invoke();
            var apps = _sessions.Read();
            if (change is null && AppVolumeContent.IsSame(apps, _apps))
                return;
            _apps = apps;
            if (AppVolumeContent.Build(apps) is { } content)
                _context!.Publish(content);
            else
                _context!.Remove(AppVolumeContent.ContentId);
        }
        catch (COMException e)
        {
            // Aygıt okurken çıkarılmış; bir sonraki okumada düzelir.
            _context?.Log($"Uygulama sesleri okunamadı: {e.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
