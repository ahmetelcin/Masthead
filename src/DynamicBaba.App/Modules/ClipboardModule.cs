using DynamicBaba.App.Platform;
using DynamicBaba.Core.Clipboard;
using DynamicBaba.Core.Modules;

namespace DynamicBaba.App.Modules;

/// <summary>Son kopyalananlar. Kapatılınca veya ada kapanınca silinir; günlüğe de yazılmaz.</summary>
public sealed class ClipboardModule : IIslandModule
{
    private readonly Lock _gate = new();
    private readonly ClipHistory _history = new();
    private ClipboardWatch? _watch;
    private IIslandContext? _context;
    private int? _peeked, _copied;

    public string Id => ClipContent.ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        _watch = new ClipboardWatch(text => Change(() => _history.Add(text, DateTimeOffset.Now)), image => Change(() => _history.Add(image, DateTimeOffset.Now)), m => context.Log(m));
        await Task.Delay(Timeout.Infinite, ct);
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
        if (ClipContent.List(_history.Items, _copied, DateTimeOffset.Now) is { } list)
            _context!.Publish(list);
        else
            _context!.Remove(ClipContent.ListId);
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
