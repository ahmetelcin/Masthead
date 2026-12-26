using Masthead.App.Platform;
using Masthead.Core.Clipboard;
using Masthead.Core.Modules;

namespace Masthead.App.Modules;

/// <summary>Son kopyalananlar. Kapatılınca veya ada kapanınca silinir; günlüğe de yazılmaz.</summary>
public sealed class ClipboardModule(ClipOptions options) : IIslandModule
{
    /// <summary>Süresi dolanlar en geç bu kadar gecikmeyle silinir.</summary>
    private static readonly TimeSpan ExpireCheck = TimeSpan.FromSeconds(20);

    private readonly Lock _gate = new();
    private readonly ClipHistory _history = new();
    private ClipboardWatch? _watch;
    private IIslandContext? _context;
    private int? _peeked, _copied;

    public string Id => ClipContent.ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        _watch = new ClipboardWatch(Add, image => Change(() => _history.Add(image, DateTimeOffset.Now)), m => context.Log(m));
        Change(() => { });
        options.Changed += Expire; // Süre kısalınca beklenmez.
        try
        {
            using var timer = new PeriodicTimer(ExpireCheck);
            while (await timer.WaitForNextTickAsync(ct))
                Expire();
        }
        finally
        {
            options.Changed -= Expire;
        }
    }

    private void Add(string text)
    {
        if (options.Settings.SkipSecrets && ClipSecret.IsIn(text))
            _context!.Log("Skipped a copy that contains a card number or an access key");
        else
            Change(() => _history.Add(text, DateTimeOffset.Now));
    }

    private void Expire()
    {
        lock (_gate)
        {
            if (options.Settings.Lifetime is { } lifetime && _history.Expire(DateTimeOffset.Now - lifetime))
                Show();
        }
    }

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
                else if (actionId == ClipContent.PinAction)
                    _history.TogglePin(id);
                else if (actionId == ClipContent.DeleteAction)
                    _history.Remove(id);
            }
            Show();
        }
        if (copy is not null && await _watch!.CopyAsync(copy))
            Change(() => _copied = copy.Id);
    }

    public ValueTask DisposeAsync()
    {
        _watch?.Dispose();
        return ValueTask.CompletedTask;
    }
}
