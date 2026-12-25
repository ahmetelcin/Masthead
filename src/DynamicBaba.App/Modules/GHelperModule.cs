using System.IO;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Asus;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Modules;

namespace DynamicBaba.App.Modules;

/// <summary>
/// ASUS dizüstünün güç modu, ısısı ve fanları. Mod G-Helper'ın ayar dosyasından izlenir;
/// sensörler panel açıkken okunur. Panel kapalıyken yalnızca, kullanıcı kapalı adaya koyduysa işlemci ısısı.
/// </summary>
public sealed class GHelperModule : IIslandModule
{
    public const string ModuleId = "ghelper";

    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(2), ClosedInterval = TimeSpan.FromSeconds(10);
    /// <summary>G-Helper dosyayı parça parça yazabilir.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(200);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private FileSystemWatcher? _watcher;
    private volatile bool _open, _showsHeat, _fileChanged = true;
    private string? _mode;
    private bool _canSwitch;
    private (string?, AsusSensors?, bool)? _shown;

    public string Id => ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        if (Directory.Exists(GHelperFile.Folder))
        {
            _watcher = new FileSystemWatcher(GHelperFile.Folder, GHelperFile.Name);
            _watcher.Changed += OnFile;
            _watcher.Created += OnFile;
            _watcher.Renamed += OnFile;
            _watcher.EnableRaisingEvents = true;
        }
        using var hardware = new AsusHardware();
        AsusSensors? sensors = hardware.Read();
        hardware.Dispose();
        while (true)
        {
            if (_fileChanged)
            {
                _fileChanged = false;
                await Task.Delay(SettleTime, ct);
                // Yarım okunduysa eski mod kalır; yazma bitince yeni haber gelir.
                if (GHelperFile.Read()?.ModeName is { } mode && mode != _mode)
                {
                    if (_mode is not null)
                        context.Notify(AsusContent.ModeNotice(mode), TimeSpan.FromSeconds(2), transient: true);
                    _mode = mode;
                }
            }
            if (_open)
            {
                sensors = hardware.Read();
                _canSwitch = GHelperShortcut.IsAvailable();
            }
            else if (_showsHeat && hardware.ReadCpuTemperature() is { } heat)
            {
                sensors = sensors is null ? null : sensors with { CpuTemperature = heat };
            }
            Publish(context, sensors);
            if (!_open)
                hardware.Dispose();
            await _wake.WaitAsync(_open ? ReadInterval : _showsHeat ? ClosedInterval : Timeout.InfiniteTimeSpan, ct);
        }
    }

    private void Publish(IIslandContext context, AsusSensors? sensors)
    {
        var state = (_mode, sensors, _canSwitch);
        if (_shown == state)
            return;
        _shown = state;
        if (AsusContent.Build(_mode, sensors, _canSwitch) is { } content)
            context.Publish(content);
        else
            context.Remove(AsusContent.ContentId);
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
