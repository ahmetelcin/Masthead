using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using Masthead.App.Platform;
using Masthead.Core.Content;
using Masthead.Core.Modules;

namespace Masthead.SteelSeries;

/// <summary>
/// SteelSeries Sonar'ın ses kanalları, EQ ayarları ve yayıncı karışımları. Sonar değişiklikleri haber vermediği için
/// okunur, ama yalnızca panel açıkken. Ses değişikliğini ise Sonar'ın sanal aygıtları her zaman haber verir. Ses tuşları
/// Sonar'ı değiştirdiği sürece adanın ses sayfasının yerine geçer; GG kapanınca hemen çekilir, sessizce bekler.
/// </summary>
internal sealed class SonarModule
{
    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PresetInterval = TimeSpan.FromMinutes(1);
    /// <summary>GG açılırken Sonar adres dosyasından sonra hazır olur; sonrasında panelin açılması beklenir.</summary>
    private static readonly TimeSpan[] Retries = [.. new[] { 1, 2, 4, 8, 15, 30, 30 }.Select(s => TimeSpan.FromSeconds(s))];

    private static readonly TimeSpan NoticeTime = TimeSpan.FromSeconds(1.5);
    /// <summary>Ses değiştikçe sık okunur, bir süre değişmeyince bırakılır.</summary>
    private static readonly TimeSpan FollowInterval = TimeSpan.FromMilliseconds(30), FollowTime = TimeSpan.FromMilliseconds(400);
    /// <summary>Ana ses değişince Sonar önce kanalları, en son (~25 ms) ana sesi yazar; hangisi olduğu ancak o zaman belli olur.</summary>
    private static readonly TimeSpan MasterDelay = TimeSpan.FromMilliseconds(45);

    /// <summary>Sonar bağlantıyı hemen koparıyorsa art arda bağlanılmaz.</summary>
    private static readonly TimeSpan MinLine = TimeSpan.FromSeconds(5);

    /// <summary>GG kapanırken ses çıkışını biraz sonra da değiştirebilir; o yüzden bir süre bakılır.</summary>
    private static readonly TimeSpan RescueTime = TimeSpan.FromSeconds(15), RescueInterval = TimeSpan.FromMilliseconds(300);

    private OutputWatch? _outputs;
    /// <summary>Sonar'ın sesi gönderdiği gerçek aygıt.</summary>
    private string? _realOutput;
    private bool _rescuing;
    /// <summary>Ses Sonar'a mı gidiyor? Yalnızca adı ve değişmesi için.</summary>
    private DefaultOutput? _output;
    private readonly SonarClient _client = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    /// <summary>Okuma ile yazma üst üste binerse eski durum yenisinin üstüne yazılırdı.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<FileSystemWatcher> _watchers = [];
    private volatile IIslandContext? _context;
    private volatile bool _open, _volumeChanged, _addressChanged, _reloadPresets, _newOutputs, _lineOpen, _lineClosed;
    private int _retry;
    private SonarState? _state;
    /// <summary>Ses tuşları şu an Sonar'ı mı değiştiriyor; ses sayfası ayarı kapalı olsa da.</summary>
    private bool _onSonar;
    /// <summary>Yayındaki sayfaların ayarları ve seçimleri.</summary>
    private SonarView _view = new();
    private string _eqChannel = SonarJson.PresetChannel, _mix = StreamMix.Personal;
    private int _eqPage;
    /// <summary>Çıkışı değiştirilecek kanal; <c>null</c> hepsi.</summary>
    private string? _routed;
    private SonarPresetLists _presets = SonarPresetLists.None;
    private DateTime _presetsAt;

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

            if (_volumeChanged && _state is { Mode: SonarMode.Classic } && !_lineClosed)
            {
                _volumeChanged = false;
                if (await FollowVolumesAsync(ct))
                {
                    await _wake.WaitAsync(_open ? ReadInterval : Timeout.InfiniteTimeSpan, ct);
                    continue;
                }
            }
            _volumeChanged = false;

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
                if (!_lineOpen)
                {
                    _lineOpen = true;
                    _ = WatchLineAsync(ct);
                }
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
        bool closed = _lineClosed;
        _lineClosed = false;
        RefreshOutput();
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
                    _newOutputs = true;
                }
                if (_newOutputs)
                {
                    _newOutputs = false;
                    WatchOutputs();
                }
                var state = await _client.ReadAsync(_presets, _context!.IsOn("streamer"), ct);
                Publish(state);
                // Öbür kanallar da çoğunlukla oyunun çıktığı aygıta gider.
                _realOutput = state.Routes.GetValueOrDefault("game") ?? _realOutput;
                // Liste büyük (1 MB'tan fazla); açılan panel ses değerleri için onu beklemesin.
                if (_reloadPresets && state.Mode == SonarMode.Classic)
                {
                    _presets = await _client.ReadPresetsAsync(ct);
                    _presetsAt = DateTime.UtcNow;
                    _reloadPresets = false;
                    Publish(state with { Presets = _presets.Media, OtherPresets = _presets.Other });
                }
                return true;
            }
            catch (Exception e) when (SonarClient.IsUnavailable(e, ct))
            {
                _client.Disconnect();
                // Kapandığı belli: GG aranırken ses göstergesi Windows'a dönmüş olsun.
                if (closed)
                    Clear(ct);
            }
        }
        Clear(ct);
        return false;
    }

    private void Clear(CancellationToken ct)
    {
        if (_state is null)
            return;
        _state = null;
        _onSonar = false;
        _context!.Remove(SonarContent.ContentId);
        _context.Remove(SonarContent.PresetsId);
        _context.Remove(SonarContent.EqChannelsId);
        _context.Remove(SonarContent.MixesId);
        _context.Remove(SonarContent.OutputsId);
        _context.Log("Sonar disconnected");
        if (!_rescuing)
            _ = LeaveVirtualOutputAsync(ct);
    }

    /// <summary>GG kapandıysa ses, artık kimsenin dinlemediği sanal aygıtta kalmasın.</summary>
    private async Task LeaveVirtualOutputAsync(CancellationToken ct)
    {
        _rescuing = true;
        try
        {
            for (long start = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(start) < RescueTime; await Task.Delay(RescueInterval, ct))
            {
                if (_state is not null)
                    return;
                // Sonar çalışıyorsa bağlantı yalnızca bir an kopmuştur veya Sonar henüz kapanıyordur.
                if (!SonarClient.IsFake && OutputSwitch.IsRunning("SteelSeriesSonar"))
                    continue;
                if (_context!.IsOn("leave-virtual") && OutputSwitch.LeaveVirtual(_realOutput) is { } name)
                    _context!.Log($"Switched the sound output: {name}");
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            _context!.Log($"Couldn't change the sound output: {e.Message}");
        }
        finally
        {
            _rescuing = false;
        }
    }

    private async Task WatchLineAsync(CancellationToken ct)
    {
        long start = Stopwatch.GetTimestamp();
        await _client.WaitForCloseAsync(ct);
        _lineClosed = true;
        Wake();
        if (MinLine - Stopwatch.GetElapsedTime(start) is var rest && rest > TimeSpan.Zero)
            await Task.Delay(rest, ct);
        _lineOpen = false;
        Wake();
    }

    private void RefreshOutput()
    {
        try
        {
            _output ??= new DefaultOutput(OnVolume);
            _output.Refresh();
        }
        catch (COMException e)
        {
            _context!.Log($"Couldn't read the sound output: {e.Message}");
        }
    }

    private void OnVolume()
    {
        _volumeChanged = true;
        Wake();
    }

    /// <summary>Klavyeden veya GG'den değiştirilen sesi izler; panel açıkken sayfada, kapalıyken bildirimle görünür.</summary>
    /// <returns>Sonar kapandıysa veya modu değiştiyse <c>false</c>: her şey yeniden okunmalı.</returns>
    private async Task<bool> FollowVolumesAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            // Çıkış değiştiyse ses sayfası, değerler okunmadan önce el değiştirsin.
            RefreshOutput();
            if (_state is { } known)
                Publish(known);
        }
        finally
        {
            _gate.Release();
        }
        await Task.Delay(MasterDelay, ct);
        try
        {
            if (await _client.ReadModeAsync(ct) != SonarMode.Classic)
                return false;
        }
        catch (Exception e) when (SonarClient.IsUnavailable(e, ct))
        {
            return false;
        }
        bool masterMoved = false;
        for (long last = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(last) < FollowTime; await Task.Delay(FollowInterval, ct))
        {
            await _gate.WaitAsync(ct);
            try
            {
                if (_state is not { Mode: SonarMode.Classic } state)
                    return false;
                var channels = await _client.ReadVolumesAsync(state.Channels.Any(c => c.Id == SonarJson.AuxId), ct);
                if (channels.SequenceEqual(state.Channels))
                    continue;
                last = Stopwatch.GetTimestamp();
                masterMoved |= SonarContent.MasterChanged(state.Channels, channels);
                // Ses Sonar'a gitmiyorsa ana sesi değil, Windows'un sesini adanın kendisi gösterir.
                var notice = !masterMoved ? SonarContent.Notice(state.Channels, channels)
                    : _onSonar ? SonarContent.MasterNotice(state.Channels, channels) : null;
                if (!_open && notice is not null && _context!.IsOn("level-notice"))
                    _context!.Notify(notice, NoticeTime, transient: true);
                Publish(state with { Channels = channels });
            }
            catch (Exception e) when (SonarClient.IsUnavailable(e, ct))
            {
                return false;
            }
            finally
            {
                _gate.Release();
            }
        }
        return true;
    }

    private void WatchOutputs()
    {
        try
        {
            _outputs ??= new OutputWatch(SonarContent.IsSonarDevice, OnVolume);
            _outputs.Refresh();
        }
        catch (COMException e)
        {
            _context!.Log($"Couldn't listen to Sonar's devices: {e.Message}");
        }
    }

    private SonarView View() => new()
    {
        VolumePage = _context!.IsOn("volume-page"),
        Outputs = _context.IsOn("sonar-outputs"),
        ChatMix = _context.IsOn("chatmix"),
        EqGame = _context.IsOn("eq-game"),
        EqChat = _context.IsOn("eq-chat"),
        EqMedia = _context.IsOn("eq-media"),
        EqMic = _context.IsOn("eq-mic"),
        Streamer = _context.IsOn("streamer"),
        MixChannels = _context.IsOn("mix-channels"),
        EqChannel = _eqChannel,
        EqPage = _eqPage,
        Mix = _mix,
    };

    private void Publish(SonarState state)
    {
        var view = View();
        bool onSonar = SonarContent.OwnsVolume(state, _output?.Name);
        if (SonarContent.IsSame(_state, state) && onSonar == _onSonar && view == _view)
            return;
        _onSonar = onSonar;
        _view = view;
        if (_state?.Mode != state.Mode)
            _context!.Log($"Sonar connected, mode: {state.Mode}");
        _state = state;
        _context!.Publish(SonarContent.Build(state, onSonar && view.VolumePage, view));
        Show(SonarContent.PresetsId, SonarContent.BuildPresets(state, view));
        Show(SonarContent.EqChannelsId, SonarContent.BuildEqChannels(state, view));
        Show(SonarContent.MixesId, SonarContent.BuildMixes(state, view));
        PublishOutputs();
    }

    private void Show(string id, IslandContent? content)
    {
        if (content is not null)
            _context!.Publish(content);
        else
            _context!.Remove(id);
    }

    private void PublishOutputs() =>
        Show(SonarContent.OutputsId, _onSonar && _view.Outputs ? SonarContent.BuildOutputs(_state!, _routed) : null);

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        _open = open;
        // Seçilen kanal unutulunca sayfa da onu göstermesin; yoksa sonraki açılışta bir kanal seçili görünürken hepsi taşınırdı.
        if (!open && _routed is not null)
        {
            return SelectAsync(() =>
            {
                _routed = null;
                PublishOutputs();
            }, ct);
        }
        if (open)
        {
            _newOutputs = true;
            if (DateTime.UtcNow - _presetsAt > PresetInterval)
                _reloadPresets = true;
            Wake();
        }
        return Task.CompletedTask;
    }

    public Task OnSliderAsync(string contentId, string sliderId, double value, CancellationToken ct) =>
        SendAsync(state => SonarContent.Request(state, sliderId, value) is { } path ? [path] : [], state => SonarContent.WithSlider(state, sliderId, value), ct);

    public async Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        if (contentId == SonarContent.OutputsId && actionId == SonarContent.NextRouteId)
        {
            await SelectAsync(() =>
            {
                _routed = SonarContent.NextRoute(_state!, _routed);
                PublishOutputs();
            }, ct);
        }
        else if (contentId == SonarContent.OutputsId)
        {
            string? routed = _routed;
            await SendAsync(state => SonarContent.RouteRequests(state, routed, actionId), state => SonarContent.WithRoute(state, routed, actionId), ct);
        }
        else if (contentId == SonarContent.EqChannelsId)
        {
            await SelectAsync(() =>
            {
                if (actionId == SonarContent.EqMoreId)
                {
                    _eqPage++;
                }
                else if (actionId.StartsWith(SonarContent.EqChannelPrefix, StringComparison.Ordinal))
                {
                    _eqChannel = actionId[SonarContent.EqChannelPrefix.Length..];
                    _eqPage = 0;
                }
                Publish(_state!);
            }, ct);
        }
        else if (contentId == SonarContent.MixesId && actionId.StartsWith(SonarContent.MixPrefix, StringComparison.Ordinal))
        {
            await SelectAsync(() =>
            {
                string mix = actionId[SonarContent.MixPrefix.Length..];
                if (StreamMix.IsMix(mix))
                    _mix = mix;
                Publish(_state!);
            }, ct);
        }
        else
        {
            var view = _view;
            await SendAsync(state => SonarContent.ActionRequest(actionId, state, view) is { } path ? [path] : [], state => SonarContent.WithAction(state, actionId, view), ct);
        }
    }

    /// <summary>Yalnızca görünümü değiştiren seçim; Sonar'a bir şey yazılmaz.</summary>
    private async Task SelectAsync(Action select, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_state is not null)
                select();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <param name="apply">İstek kabul edilince beklenen durum; sonraki okuma gerçeğiyle değiştirir.</param>
    private async Task SendAsync(Func<SonarState, IReadOnlyList<string>> request, Func<SonarState, SonarState> apply, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_state is not { } state || request(state) is not { Count: > 0 } paths)
                return;
            // Mod son okumadan sonra değişmiş olabilir; öbür kipin kanallarına yazılmaz.
            if (await _client.ReadModeAsync(ct) != state.Mode)
            {
                Wake();
                return;
            }
            foreach (string path in paths)
                await _client.PutAsync(path, ct);
            Publish(apply(state));
        }
        catch (Exception e) when (SonarClient.IsUnavailable(e, ct))
        {
            _context?.Log($"Sonar request failed: {e.Message}");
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

    public Task OnSettingsAsync(CancellationToken ct)
    {
        Wake();
        return Task.CompletedTask;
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
        _outputs?.Dispose();
        _output?.Dispose();
        _client.Dispose();
        return ValueTask.CompletedTask;
    }
}
