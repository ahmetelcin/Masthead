using Masthead.App.Platform;
using Masthead.Core.Clipboard;
using Masthead.Core.Modules;
using Microsoft.Win32;

namespace Masthead.App.Modules;

/// <summary>Son kopyalananlar. Kapatılınca veya ada kapanınca silinir; günlüğe de yazılmaz.</summary>
public sealed class ClipboardModule(ClipOptions options) : IIslandModule
{
    private readonly Lock _gate = new();
    private readonly ClipHistory _history = new();
    private ClipboardWatch? _watch;
    private Timer? _timer;
    private IIslandContext? _context;
    private int? _peeked, _copied;

    public string Id => ClipContent.ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        using var timer = _timer = new Timer(_ => Expire());
        _watch = new ClipboardWatch(options, Add, image => Change(() => _history.Add(image, DateTimeOffset.Now)), Skipped, Cleared, m => context.Log(m));
        Change(() => { });
        options.Changed += Expire; // Süre kısalınca beklenmez.
        SystemEvents.SessionSwitch += OnSession;
        try
        {
            await Task.Delay(Timeout.Infinite, ct);
        }
        finally
        {
            options.Changed -= Expire;
            SystemEvents.SessionSwitch -= OnSession;
            lock (_gate)
                _timer = null;
        }
    }

    private void Add(string text)
    {
        if (options.Settings.SkipSecrets && ClipSecret.Find(text) is { } rule)
            Skipped(rule);
        else
            Change(() => _history.Add(text, DateTimeOffset.Now, options.Settings.MaskSuspects && ClipSuspect.IsIn(text)));
    }

    /// <param name="rule">Günlüğe yalnızca kuralın adı girer.</param>
    private void Skipped(string rule)
    {
        lock (_gate)
            _history.Leave();
        _context!.Log($"Skipped a copy, rule: {rule}");
    }

    private void Cleared()
    {
        lock (_gate)
        {
            if (!_history.Cleared(DateTimeOffset.Now))
                return;
            Show();
        }
        _context!.Log("Removed a copy, rule: clipboard-cleared");
    }

    private void OnSession(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock && options.Settings.ClearOnLock)
            Change(_history.ClearAll);
    }

    private void Expire()
    {
        lock (_gate)
        {
            if (_history.Expire(DateTimeOffset.Now, options.Settings.Lifetime))
                Show();
            else
                Schedule();
        }
    }

    /// <summary>Yoklama yok: sıradaki silinecek ana kurulur.</summary>
    private void Schedule() => _timer?.Change(_history.NextEnd(options.Settings.Lifetime) is { } end
        ? TimeSpan.FromMilliseconds(Math.Max(50, (end - DateTimeOffset.Now).TotalMilliseconds + 50)) : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    private void Change(Action change)
    {
        lock (_gate)
        {
            change();
            Show();
        }
    }

    private void Show()
    {
        Schedule();
        _context!.Publish(ClipContent.List(_history.Items, _copied, DateTimeOffset.Now));
        if (_history.Find(_peeked) is { } clip)
            _context.Publish(ClipContent.Detail(clip, clip.Id == _copied));
        else
            _context.Remove(ClipContent.DetailId);
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        // Açılınca "5 dk" gibi süreler yenilenir, kapanınca ikinci menü unutulur.
        if (_context is not null)
            Change(() => _peeked = _copied = null);
        return Task.CompletedTask;
    }

    public async Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        if (ClipContent.Peeked(actionId) is { } peeked)
        {
            Change(() => _peeked = peeked);
            return;
        }
        Clip? copy = null;
        lock (_gate)
        {
            if (ClipContent.Copied(actionId) is { } row)
                copy = _history.Find(row);
            else if (contentId == ClipContent.ListId && actionId == ClipContent.ClearAction)
                _history.Clear();
            else if (contentId == ClipContent.DetailId && _peeked is { } id)
            {
                if (actionId == ClipContent.CopyAction)
                    copy = _history.Find(id);
                else if (actionId == ClipContent.KeepAction)
                    _history.Keep(id);
                else if (actionId == ClipContent.PinAction)
                    _history.TogglePin(id);
                else if (actionId == ClipContent.DeleteAction)
                    _history.Remove(id);
            }
            Show();
        }
        if (copy is not null && await _watch!.CopyAsync(copy))
            Change(() =>
            {
                _copied = copy.Id;
                _history.Leave();
            });
    }

    public ValueTask DisposeAsync()
    {
        _watch?.Dispose();
        return ValueTask.CompletedTask;
    }
}
