using DynamicBaba.Core.Content;
using DynamicBaba.Core.Modules;

namespace DynamicBaba.App.Modules;

/// <summary>Tray'deki test menüsünün içerik kaynağı.</summary>
public sealed class TestModule : IIslandModule
{
    public const string ModuleId = "test";
    private const string ActivityId = "activity";
    private const string StopAction = "stop";

    private volatile IIslandContext? _context;
    private int _count;

    public string Id => ModuleId;

    public Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        return Task.CompletedTask;
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        if (actionId == StopAction)
            Merge();
        return Task.CompletedTask;
    }

    public void SendNotification()
    {
        int n = Interlocked.Increment(ref _count);
        _context?.Notify(new IslandContent($"n{n}", $"Test bildirimi {n}", "Bu sahte bir bildirim.", new IslandIcon("\uEA8F")));
    }

    public void Split() => _context?.Publish(new IslandContent(ActivityId, "Test etkinliği", "Küçük hapta duran içerik",
        new IslandIcon("\uE916"), 0.65, [new IslandAction(StopAction, "Bitir", new IslandIcon("\uE71A"))]));

    public void Merge() => _context?.Remove(ActivityId);

    public ValueTask DisposeAsync()
    {
        _context = null;
        return ValueTask.CompletedTask;
    }
}
