using System.Diagnostics;
using System.Runtime.InteropServices;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Audio;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.Sonar;

namespace DynamicBaba.App.Modules;

/// <summary>
/// Ses tuşlarının değiştirdiği sesi gösterir. Varsayılan aygıt Sonar'ınsa Sonar'ın ana sesini,
/// değilse Windows'un sesini izler.
/// </summary>
public sealed class VolumeModule : IIslandModule
{
    public const string ModuleId = "volume";

    private static readonly TimeSpan NoticeTime = TimeSpan.FromSeconds(1.5);
    /// <summary>
    /// Tuşa basınca Windows'un haberi Sonar'ın yeni değerinden önce gelebilir. Ses değiştikçe sık
    /// okunur, bir süre değişmeyince bırakılır.
    /// </summary>
    private static readonly TimeSpan FollowInterval = TimeSpan.FromMilliseconds(30), FollowTime = TimeSpan.FromMilliseconds(400);

    private readonly SonarClient _sonar = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DefaultOutput? _output;
    private volatile IIslandContext? _context;
    private VolumeState? _state;

    public string Id => ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        _output = new DefaultOutput(Wake);
        while (true)
        {
            await RefreshAsync(notify: true, ct);
            for (long last = Stopwatch.GetTimestamp(); _state is { Source: VolumeSource.Sonar } && Stopwatch.GetElapsedTime(last) < FollowTime;)
            {
                await Task.Delay(FollowInterval, ct);
                if (await RefreshAsync(notify: true, ct))
                    last = Stopwatch.GetTimestamp();
            }
            await _wake.WaitAsync(ct);
        }
    }

    /// <returns>Ses değiştiyse <c>true</c>.</returns>
    private async Task<bool> RefreshAsync(bool notify, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var now = await ReadAsync(ct);
            if (now == _state)
                return false;
            if (now is null)
            {
                _state = null;
                _context!.Remove(VolumeContent.ContentId);
                return true;
            }
            // Panel açıkken değer zaten sayfada görünür; ada bu bildirimi kendisi atar.
            if (notify && VolumeContent.Notice(_state, now) is { } notice)
                _context!.Notify(notice, NoticeTime, transient: true);
            _state = now;
            _context!.Publish(VolumeContent.Build(now));
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<VolumeState?> ReadAsync(CancellationToken ct)
    {
        try
        {
            _output!.Refresh();
            if (_output.Name is not { } device)
                return null;
            if (VolumeContent.IsSonarDevice(device))
            {
                var (reachable, master) = await ReadSonarAsync(ct);
                if (reachable)
                    return master is { } m ? new VolumeState(device, m.Volume, m.Muted, VolumeSource.Sonar) : null;
            }
            var (level, muted) = _output.Read();
            return new VolumeState(device, level, muted, VolumeSource.Windows);
        }
        catch (COMException)
        {
            // Aygıt okurken çıkarıldı; yenisi için ayrıca haber gelir.
            return null;
        }
    }

    /// <returns>Sonar'a ulaşılamadıysa ilk değer <c>false</c>; yayıncı modundaysa ana ses <c>null</c>.</returns>
    private async Task<(bool Reachable, SonarChannel? Master)> ReadSonarAsync(CancellationToken ct)
    {
        // Sonar yeniden başladıysa portu değişmiştir; adres bir kez yeniden sorulur.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (!_sonar.IsConnected && !await _sonar.ConnectAsync(ct))
                    break;
                return (true, await _sonar.ReadModeAsync(ct) == SonarMode.Classic ? await _sonar.ReadMasterAsync(ct) : null);
            }
            catch (Exception e) when (SonarClient.IsUnavailable(e, ct))
            {
                _sonar.Disconnect();
            }
        }
        return (false, null);
    }

    public Task OnSliderAsync(string contentId, string sliderId, double value, CancellationToken ct) =>
        ChangeAsync(state => state with { Level = value }, ct);

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) =>
        ChangeAsync(state => state with { Muted = !state.Muted }, ct);

    private async Task ChangeAsync(Func<VolumeState, VolumeState> change, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_state is not { } old)
                return;
            var next = change(old);
            if (old.Source == VolumeSource.Sonar)
            {
                if (await _sonar.ReadModeAsync(ct) != SonarMode.Classic)
                {
                    Wake();
                    return;
                }
                if (next.Level != old.Level)
                    await _sonar.PutAsync(SonarContent.MasterVolumeRequest(next.Level), ct);
                if (next.Muted != old.Muted)
                    await _sonar.PutAsync(SonarContent.MasterMuteRequest(next.Muted), ct);
            }
            else
            {
                if (next.Level != old.Level)
                    _output!.SetLevel(next.Level);
                if (next.Muted != old.Muted)
                    _output!.SetMuted(next.Muted);
            }
            _state = next;
            _context!.Publish(VolumeContent.Build(next));
        }
        catch (Exception e) when (e is COMException || SonarClient.IsUnavailable(e, ct))
        {
            _context?.Log($"Ses değiştirilemedi: {e.Message}");
            Wake();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>GG sonradan açıldıysa veya kapandıysa kaynak değişmiştir; panel açılınca yeniden bakılır.</summary>
    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        if (!open)
            // Ana ses Sonar sayfasından değiştirilmiş olabilir; bildirim göstermeden güncellenir.
            return _output is null ? Task.CompletedTask : RefreshAsync(notify: false, ct);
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
        _output?.Dispose();
        _sonar.Dispose();
        return ValueTask.CompletedTask;
    }
}
