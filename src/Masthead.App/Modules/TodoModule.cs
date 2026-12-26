using Masthead.App.Platform;
using Masthead.Core.Modules;
using Masthead.Core.Todos;

namespace Masthead.App.Modules;

/// <summary>Yapılacaklar listesi. Kişisel olduğu için şifreli saklanır; günlüğe yazılmaz.</summary>
/// <param name="path">Verilmezse yalnızca bellekte durur.</param>
internal sealed class TodoModule(string? path) : IIslandModule
{
    private readonly Lock _gate = new();
    private readonly SecretFile _file = new(path);
    private TodoList _list = new();
    private IIslandContext? _context;
    private int? _peeked;
    private bool _notSaved;

    public string Id => TodoContent.ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        lock (_gate)
        {
            _context = context;
            _list = TodoList.Parse(_file.Read());
            Show();
        }
        await Task.Delay(Timeout.Infinite, ct);
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        lock (_gate)
        {
            if (TodoContent.Peeked(actionId) is { } peeked)
            {
                _peeked = peeked;
                Show();
            }
            else if (TodoContent.Toggled(actionId) is { } toggled)
                Change(() => _list.Toggle(toggled));
            else if (actionId == TodoContent.ClearAction)
                Change(_list.ClearDone);
            else if (actionId == TodoContent.RemoveAction && _peeked is { } removed)
                Change(() => _list.Remove(removed));
        }
        return Task.CompletedTask;
    }

    public Task OnReplyAsync(string contentId, string replyId, string text, CancellationToken ct)
    {
        lock (_gate)
        {
            _peeked = null;
            Change(() => _list.Add(text));
        }
        return Task.CompletedTask;
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        lock (_gate)
        {
            if (_context is null || _peeked is null)
                return Task.CompletedTask;
            _peeked = null;
            Show();
        }
        return Task.CompletedTask;
    }

    private void Change(Action change)
    {
        change();
        _notSaved = !_file.Write(_list.Serialize());
        if (_notSaved)
            _context!.Log("Couldn't save the to-do list");
        Show();
    }

    private void Show()
    {
        _context!.Publish(TodoContent.List(_list));
        _context.Publish(TodoContent.Entry(_list, _list.Find(_peeked), _notSaved));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
