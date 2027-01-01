using System.IO;
using System.Media;
using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Core.Timers;

namespace Masthead.App.Modules;

/// <summary>Zamanlayıcı ve kronometre. Aynı anda bir tane çalışır; ada yeniden açılınca kaldığı yerden sürer.</summary>
/// <param name="file">Durumun saklandığı dosya; <c>null</c> ise saklanmaz.</param>
public sealed class TimerModule(string? file) : IIslandModule
{
    private static readonly TimeSpan NoticeTime = TimeSpan.FromSeconds(10), LateAfter = TimeSpan.FromSeconds(30);
    /// <summary>Bilgisayar uyuyup uyanınca bekleme gecikebilir; kalan süre bu aralıkla yeniden hesaplanır.</summary>
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(30);

    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private volatile IIslandContext? _context;
    private TimerState? _state;
    private int _attempt;
    /// <summary>Son yazılan süre anlaşılmadı.</summary>
    private bool _unclear;

    public string Id => TimerContent.ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        lock (_gate)
            _state = Load();
        bool restored = true;
        while (true)
        {
            var wait = Timeout.InfiniteTimeSpan;
            lock (_gate)
            {
                var now = DateTimeOffset.UtcNow;
                if (_state is { Length: { } length } done && done.IsDone(now))
                {
                    bool late = restored && now - (done.Since + (length - done.Elapsed)) > LateAfter;
                    Set(null);
                    context.Notify(TimerContent.Finished(length, late), NoticeTime);
                    _ = Task.Run(Ring, ct);
                }
                Show(now);
                if (_state is { IsPaused: false } running)
                {
                    wait = TimerContent.NextChange(running, now);
                    wait = wait < MaxWait ? wait : MaxWait;
                }
            }
            restored = false;
            await _wake.WaitAsync(wait, ct);
        }
    }

    /// <summary>Durumu değişmeyen içerik yeniden yayınlanmaz; süreyi ada kendisi ilerletir.</summary>
    private (TimerState? State, string? Fact)? _shown;

    private void Show(DateTimeOffset now)
    {
        var content = _state is { } state ? TimerContent.Build(state, now) : TimerContent.Idle;
        var shown = (_state, content.Facts?[0].Text);
        if (_shown == shown)
            return;
        _shown = shown;
        _context!.Publish(content);
        if (_state is null)
            _context.Publish(TimerContent.Custom(_attempt, failed: false));
        else
            _context.Remove(TimerContent.CustomId);
    }

    /// <summary>Anlaşılmayan yazının uyarısı, ada kapanıp yeniden açılınca durmasın.</summary>
    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        lock (_gate)
        {
            if (!open && _unclear && _state is null)
                _context?.Publish(TimerContent.Custom(_attempt, failed: false));
            _unclear &= open;
        }
        return Task.CompletedTask;
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;
            if (TimerContent.Preset(actionId) is { } length)
                Set(TimerState.Start(length, now));
            else if (actionId == TimerContent.StopwatchAction)
                Set(TimerState.Start(null, now));
            else if (actionId == TimerContent.StopAction)
                Set(null);
            else if (_state is { } state && actionId == TimerContent.ToggleAction)
                Set(state.Toggle(now));
            else if (_state is { } counting && actionId == TimerContent.AddAction)
                Set(counting.Add(TimeSpan.FromMinutes(1)));
        }
        Wake();
        return Task.CompletedTask;
    }

    public Task OnReplyAsync(string contentId, string replyId, string text, CancellationToken ct)
    {
        lock (_gate)
        {
            _attempt++;
            if (TimerState.ParseLength(text) is { } length)
                Set(TimerState.Start(length, DateTimeOffset.UtcNow));
            else
                _context!.Publish(TimerContent.Custom(_attempt, failed: true));
            _unclear = _state is null;
        }
        Wake();
        return Task.CompletedTask;
    }

    private void Set(TimerState? state)
    {
        _state = state;
        if (file is null)
            return;
        try
        {
            if (state is null)
                File.Delete(file);
            else
                File.WriteAllText(file, state.Serialize());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _context?.Log($"Couldn't save the timer: {e.Message}");
        }
    }

    private TimerState? Load()
    {
        try
        {
            return file is not null && File.Exists(file) ? TimerState.Deserialize(File.ReadAllText(file)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void Ring()
    {
        string sound = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Media\Windows Notify Calendar.wav");
        if (!File.Exists(sound))
        {
            SystemSounds.Exclamation.Play();
            return;
        }
        using var player = new SoundPlayer(sound);
        player.PlaySync();
        player.PlaySync();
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

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
