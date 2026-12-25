using System.IO;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.Sonar;

namespace DynamicBaba.App.Modules;

/// <summary>
/// SteelSeries Sonar'ın ses kanalları ve medya EQ'su. Sonar değişiklikleri haber vermediği için
/// okunur, ama yalnızca panel açıkken. GG kapalıysa sessizce bekler.
/// </summary>
public sealed class SonarModule : IIslandModule
{
    public const string ModuleId = "sonar";

    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PresetInterval = TimeSpan.FromMinutes(1);
    /// <summary>GG açılırken Sonar adres dosyasından sonra hazır olur; sonrasında panelin açılması beklenir.</summary>
    private static readonly TimeSpan[] Retries = [.. new[] { 1, 2, 4, 8, 15, 30, 30 }.Select(s => TimeSpan.FromSeconds(s))];

    private readonly SonarClient _client = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    /// <summary>Okuma ile yazma üst üste binerse eski durum yenisinin üstüne yazılırdı.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<FileSystemWatcher> _watchers = [];
    private volatile IIslandContext? _context;
    private volatile bool _open, _addressChanged, _reloadPresets;
    private int _retry;
    private SonarState? _state;
    private SonarPreset[] _presets = [];
    private DateTime _presetsAt;

    public string Id => ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        Watch();
        while (true)
        {
            if (_addressChanged)
            {
                _addressChanged = false;
                _client.Disconnect();
                _retry = 0;
            }

            bool connected;
            await _gate.WaitAsync(ct);
            try
            {
                connected = await RefreshAsync(ct);
            }
            finally
            {
                _gate.Release();
            }

            var wait = Timeout.InfiniteTimeSpan;
            if (connected)
            {
                _retry = 0;
                if (_open)
                    wait = ReadInterval;
            }
            else if (_retry < Retries.Length)
            {
                wait = Retries[_retry++];
            }
            await _wake.WaitAsync(wait, ct);
        }
    }

    private async Task<bool> RefreshAsync(CancellationToken ct)
    {
        // Bağlantı koptuysa Sonar yeni bir porta geçmiş olabilir; adres bir kez yeniden sorulur.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (!_client.IsConnected)
                {
                    if (!await _client.ConnectAsync(ct))
                        break;
                    _reloadPresets = true;
                }
                var state = await _client.ReadAsync(_presets, ct);
                Publish(state);
                // Liste büyük (1 MB'tan fazla); açılan panel ses değerleri için onu beklemesin.
                if (_reloadPresets && state.Mode == SonarMode.Classic)
                {
                    _presets = await _client.ReadPresetsAsync(ct);
                    _presetsAt = DateTime.UtcNow;
                    _reloadPresets = false;
                    Publish(state with { Presets = _presets });
                }
                return true;
            }
            catch (Exception e) when (SonarClient.IsUnavailable(e, ct))
            {
                _client.Disconnect();
            }
        }
        if (_state is not null)
        {
            _state = null;
            _context!.Remove(SonarContent.ContentId);
            _context.Remove(SonarContent.PresetsId);
            _context.Log("Sonar bağlantısı kapandı");
        }
        return false;
    }

    private void Publish(SonarState state)
    {
        if (SonarContent.IsSame(_state, state))
            return;
        if (_state?.Mode != state.Mode)
            _context!.Log($"Sonar bağlı, mod: {state.Mode}");
        _state = state;
        _context!.Publish(SonarContent.Build(state));
        if (SonarContent.BuildPresets(state) is { } presets)
            _context.Publish(presets);
        else
            _context.Remove(SonarContent.PresetsId);
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        _open = open;
        if (open)
        {
            if (DateTime.UtcNow - _presetsAt > PresetInterval)
                _reloadPresets = true;
            Wake();
        }
        return Task.CompletedTask;
    }

    public Task OnSliderAsync(string contentId, string sliderId, double value, CancellationToken ct) =>
        SendAsync(_ => SonarContent.SliderRequest(sliderId, value), state => SonarContent.WithSlider(state, sliderId, value), ct);

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) =>
        SendAsync(state => SonarContent.ActionRequest(actionId, state), state => SonarContent.WithAction(state, actionId), ct);

    /// <param name="apply">İstek kabul edilince beklenen durum; sonraki okuma gerçeğiyle değiştirir.</param>
    private async Task SendAsync(Func<SonarState, string?> request, Func<SonarState, SonarState> apply, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_state is not { Mode: SonarMode.Classic } state || request(state) is not { } path)
                return;
            // Mod son okumadan sonra değişmiş olabilir; yayıncı modunda klasik kanala yazılmaz.
            if (await _client.ReadModeAsync(ct) != SonarMode.Classic)
            {
                Wake();
                return;
            }
            await _client.PutAsync(path, ct);
            Publish(apply(state));
        }
        catch (Exception e) when (SonarClient.IsUnavailable(e, ct))
        {
            _context?.Log($"Sonar isteği uygulanamadı: {e.Message}");
            Wake();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Watch()
    {
        foreach (string folder in SonarClient.Folders.Where(Directory.Exists))
        {
            var watcher = new FileSystemWatcher(folder, SonarClient.AddressFile);
            watcher.Created += OnAddressFile;
            watcher.Changed += OnAddressFile;
            watcher.Renamed += OnAddressFile;
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }
    }

    private void OnAddressFile(object sender, FileSystemEventArgs e)
    {
        _addressChanged = true;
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
        foreach (var watcher in _watchers)
            watcher.Dispose();
        _client.Dispose();
        return ValueTask.CompletedTask;
    }
}
