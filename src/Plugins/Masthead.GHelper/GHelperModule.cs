using System.IO;
using System.Text.Json;
using Masthead.Core.Content;
using Masthead.Core.Modules;

namespace Masthead.GHelper;

/// <summary>
/// ASUS dizüstünün güç modu, ısısı ve fanları. Modlar ve şarj sınırı G-Helper'ın ayar dosyasından izlenir;
/// sensörler panel açıkken okunur. Panel kapalıyken yalnızca işlemci ısısı: kapalı adadaysa veya ısınma uyarısı açıksa.
/// </summary>
public sealed class GHelperModule : IIslandModule
{
    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(2), ClosedInterval = TimeSpan.FromSeconds(10);
    /// <summary>G-Helper dosyayı parça parça yazabilir.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(200);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly HeatAlarm _heat = new();
    private FileSystemWatcher? _watcher;
    private volatile bool _open, _showsHeat, _fileChanged = true;
    private GHelperConfig? _config;
    private bool _canSwitch, _canSelect;
    private string? _shown;

    public string Id => "ghelper";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        using var hardware = new AsusHardware();
        AsusSensors? sensors = null;
        bool first = true;
        while (true)
        {
            Watch();
            if (_fileChanged)
            {
                _fileChanged = false;
                await Task.Delay(SettleTime, ct);
                // Yarım okunduysa eskisi kalır; yazma bitince yeni haber gelir.
                if (GHelperFile.Read() is { } config)
                {
                    Announce(context, _config, config);
                    _config = config;
                }
            }
            var options = AsusOptions.From(context.IsOn);
            if (context.IsOn("hide-closed") && !GHelperShortcut.IsRunning())
            {
                if (_shown is not null)
                    context.Remove(AsusContent.ContentId);
                (_shown, sensors, first) = (null, null, true);
                hardware.Dispose();
                await _wake.WaitAsync(ClosedInterval, ct);
                continue;
            }

            bool warns = context.IsOn("heat-warning");
            int? heat = null;
            bool wanted = _showsHeat && options.CpuTemperature || warns;
            if (_open || first)
            {
                sensors = hardware.Read(options.Query);
                heat = sensors?.CpuTemperature;
                _canSwitch = GHelperShortcut.IsAvailable();
                _canSelect = GHelperShortcut.CanSelect();
                first = false;
            }
            else if (wanted && sensors is not null)
            {
                // Okunamazsa eskisi ekranda donup kalmaz.
                heat = hardware.ReadCpuTemperature();
                sensors = sensors with { CpuTemperature = heat };
            }
            if (warns && _heat.Check(heat, TimeSpan.FromMilliseconds(Environment.TickCount64)))
                context.Notify(AsusContent.HeatNotice(heat!.Value), TimeSpan.FromSeconds(5));
            Publish(context, sensors, options);
            if (!_open)
                hardware.Dispose();
            await _wake.WaitAsync(_open ? ReadInterval : ClosedInterval, ct);
        }
    }

    /// <summary>G-Helper sonradan kurulabilir; klasör belirince izlenir.</summary>
    private void Watch()
    {
        if (_watcher is not null || !Directory.Exists(GHelperFile.Folder))
            return;
        _watcher = new FileSystemWatcher(GHelperFile.Folder, GHelperFile.Name);
        _watcher.Changed += OnFile;
        _watcher.Created += OnFile;
        _watcher.Renamed += OnFile;
        _watcher.EnableRaisingEvents = true;
        _fileChanged = true;
    }

    private static void Announce(IIslandContext context, GHelperConfig? old, GHelperConfig config)
    {
        if (old is null)
            return;
        if (config.ModeName is { } mode && mode != old.ModeName && context.IsOn("mode-notice"))
            context.Notify(AsusContent.ModeNotice(mode), TimeSpan.FromSeconds(2), transient: true);
        if (AsusContent.GpuModeName(config) is { } gpu && AsusContent.GpuModeName(old) is { } before && gpu != before && context.IsOn("gpu-notice"))
            context.Notify(AsusContent.GpuModeNotice(gpu), TimeSpan.FromSeconds(2), transient: true);
    }

    private void Publish(IIslandContext context, AsusSensors? sensors, AsusOptions options)
    {
        var content = AsusContent.Build(_config?.ModeName, sensors, _canSwitch, _config, options, _canSelect);
        // Listeler değerle karşılaştırılmaz; aynı içerik yeniden yayınlanmasın diye metne bakılır.
        string? state = content is null ? null : JsonSerializer.Serialize(content);
        if (_shown == state)
            return;
        _shown = state;
        if (content is not null)
            context.Publish(content);
        else
            context.Remove(AsusContent.ContentId);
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

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        // G-Helper son okumadan sonra kapanmış olabilir.
        if (actionId == AsusContent.NextModeAction && GHelperShortcut.IsAvailable())
            GHelperShortcut.Send();
        else if (ModeKeys.Find(actionId) is { } key && key.Mode != _config?.Mode && GHelperShortcut.IsAvailable(key))
            GHelperShortcut.Send(key);
        return Task.CompletedTask;
    }

    private void OnFile(object sender, FileSystemEventArgs e)
    {
        _fileChanged = true;
        Wake();
    }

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

    public ValueTask DisposeAsync()
    {
        _watcher?.Dispose();
        return ValueTask.CompletedTask;
    }
}
