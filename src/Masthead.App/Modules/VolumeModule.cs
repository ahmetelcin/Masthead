using System.Runtime.InteropServices;
using Masthead.App.Platform;
using Masthead.Core.Audio;
using Masthead.Core.Modules;

namespace Masthead.App.Modules;

/// <summary>
/// Windows'un varsayılan çıkışının sesi. Ses tuşlarını başka bir program yönetiyorsa (ör. Sonar) onun
/// eklentisi bu sayfanın yerine geçer; eklenti çekilince buradaki güncel değer yeniden görünür.
/// </summary>
public sealed class VolumeModule : IIslandModule
{
    public const string ModuleId = "volume";

    private static readonly TimeSpan NoticeTime = TimeSpan.FromSeconds(1.5);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly Lock _gate = new();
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
            Refresh();
            await _wake.WaitAsync(ct);
        }
    }

    private void Refresh()
    {
        lock (_gate)
        {
            var now = Read();
            if (now == _state)
                return;
            // Panel açıkken değer zaten sayfada görünür; ada bu bildirimi kendisi atar.
            if (now is not null && VolumeContent.Notice(_state, now) is { } notice)
                _context!.Notify(notice, NoticeTime, transient: true);
            _state = now;
            if (now is null)
                _context!.Remove(VolumeContent.ContentId);
            else
                _context!.Publish(VolumeContent.Build(now));
        }
    }

    private VolumeState? Read()
    {
        try
        {
            _output!.Refresh();
            if (_output.Name is not { } device)
                return null;
            var (level, muted) = _output.Read();
            return new VolumeState(device, level, muted);
        }
        catch (COMException)
        {
            // Aygıt okurken çıkarıldı; yenisi için ayrıca haber gelir.
            return null;
        }
    }

    public Task OnSliderAsync(string contentId, string sliderId, double value, CancellationToken ct) =>
        Change(state => state with { Level = value });

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) =>
        Change(state => state with { Muted = !state.Muted });

    private Task Change(Func<VolumeState, VolumeState> change)
    {
        lock (_gate)
        {
            if (_state is not { } old)
                return Task.CompletedTask;
            var next = change(old);
            try
            {
                if (next.Level != old.Level)
                    _output!.SetLevel(next.Level);
                if (next.Muted != old.Muted)
                    _output!.SetMuted(next.Muted);
                _state = next;
                _context!.Publish(VolumeContent.Build(next));
            }
            catch (COMException e)
            {
                _context?.Log($"Couldn't change the volume: {e.Message}");
                Wake();
            }
        }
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
        lock (_gate)
            _output?.Dispose();
        return ValueTask.CompletedTask;
    }
}
