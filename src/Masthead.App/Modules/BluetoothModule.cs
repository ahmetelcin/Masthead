using System.Collections.Concurrent;
using Masthead.App.Platform;
using Masthead.Core.Bluetooth;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace Masthead.App.Modules;

/// <summary>Bağlı Bluetooth aygıtları. Bağlanma ve kopmayı Windows haber verir; pil panel açılınca okunur.</summary>
public sealed class BluetoothModule : IIslandModule
{
    public const string ModuleId = "bluetooth";

    private const string ContainerId = "System.Devices.Aep.ContainerId";
    /// <summary>Windows'un Bluetooth aygıt düğümüne yazdığı pil yüzdesi.</summary>
    private const string BatteryLevel = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";

    /// <summary>Bağlanırken aygıt birkaç kez görünüp kaybolabilir, pili de biraz sonra gelir.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    /// <summary>Aynı aygıt klasik ve LE olarak iki ayrı kayıtla bağlanabilir; anahtar kayıt kimliğidir.</summary>
    private readonly ConcurrentDictionary<string, (string Container, string Name)> _links = new(StringComparer.Ordinal);
    private readonly List<DeviceWatcher> _watchers = [];
    private readonly SemaphoreSlim _wake = new(0, 1);
    private volatile bool _linksChanged;
    private int _enumerating;

    public string Id => ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        string[] selectors =
        [
            BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected),
            BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected),
        ];
        _enumerating = selectors.Length;
        foreach (string selector in selectors)
        {
            var watcher = DeviceInformation.CreateWatcher(selector, [ContainerId]);
            watcher.Added += OnAdded;
            watcher.Removed += OnRemoved;
            watcher.Updated += OnUpdated;
            watcher.EnumerationCompleted += OnEnumerated;
            _watchers.Add(watcher);
            watcher.Start();
        }

        BluetoothPeer[]? shown = null;
        while (true)
        {
            await _wake.WaitAsync(ct);
            if (_enumerating > 0)
                continue;
            if (_linksChanged && shown is not null)
                await Task.Delay(SettleTime, ct);
            _linksChanged = false;

            var peers = await ReadPeersAsync();
            ct.ThrowIfCancellationRequested();
            if (shown is not null && peers.SequenceEqual(shown))
                continue;
            // Açılışta zaten bağlı olanlar bildirilmez.
            if (shown is not null)
            {
                foreach (var notice in BluetoothContent.Notices(shown, peers))
                    context.Notify(notice, transient: true);
            }
            shown = peers;
            if (BluetoothContent.Build(peers) is { } content)
                context.Publish(content);
            else
                context.Remove(BluetoothContent.ContentId);
        }
    }

    private async Task<BluetoothPeer[]> ReadPeersAsync()
    {
        var peers = new List<BluetoothPeer>();
        foreach (var (container, name) in _links.Values.DistinctBy(l => l.Container).OrderBy(l => l.Name, StringComparer.CurrentCulture))
            peers.Add(new BluetoothPeer(container, name, await ReadBatteryAsync(container)));
        return [.. peers];
    }

    private static async Task<int?> ReadBatteryAsync(string container)
    {
        if (!Guid.TryParse(container, out var id))
            return null;
        var nodes = await DeviceInformation.FindAllAsync($"System.Devices.ContainerId:=\"{id:B}\"", [BatteryLevel], DeviceInformationKind.Device).OnPool();
        return nodes.Select(n => n.Properties.TryGetValue(BatteryLevel, out object? value) && value is byte level ? (int?)Math.Min((int)level, 100) : null)
            .FirstOrDefault(level => level is not null);
    }

    private void OnAdded(DeviceWatcher sender, DeviceInformation device)
    {
        string container = device.Properties.TryGetValue(ContainerId, out object? value) && value is Guid id ? id.ToString()
            : device.Id[^Math.Min(device.Id.Length, ContentRules.MaxId)..];
        _links[device.Id] = (container, device.Name is { Length: > 0 } name ? name : Texts.Get("bluetooth.device"));
        Changed();
    }

    private void OnRemoved(DeviceWatcher sender, DeviceInformationUpdate device)
    {
        if (_links.TryRemove(device.Id, out _))
            Changed();
    }

    /// <summary>Boş ama gerekli: Windows, üç olayı birden dinlemeyen izleyiciye değişiklikleri yollamayabilir.</summary>
    private void OnUpdated(DeviceWatcher sender, DeviceInformationUpdate device)
    {
    }

    private void OnEnumerated(DeviceWatcher sender, object e)
    {
        Interlocked.Decrement(ref _enumerating);
        Wake();
    }

    private void Changed()
    {
        _linksChanged = true;
        Wake();
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        if (open)
            Wake();
        return Task.CompletedTask;
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;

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
        foreach (var watcher in _watchers)
        {
            watcher.Added -= OnAdded;
            watcher.Removed -= OnRemoved;
            watcher.Updated -= OnUpdated;
            watcher.EnumerationCompleted -= OnEnumerated;
            if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                watcher.Stop();
        }
        return ValueTask.CompletedTask;
    }
}
