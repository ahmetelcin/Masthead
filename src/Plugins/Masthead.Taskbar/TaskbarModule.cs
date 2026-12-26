using System.Diagnostics;
using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Progress;

namespace Masthead.Taskbar;

/// <summary>Görev çubuğunda ilerleme gösteren programların yüzdesi. Süren iş yokken görünmez.</summary>
public sealed class TaskbarModule : IIslandModule
{
    private static readonly TimeSpan Busy = TimeSpan.FromSeconds(1), Idle = TimeSpan.FromSeconds(10), Recheck = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _wake = new(0, 1);

    public string Id => "taskbar";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        using var taskbar = new TaskbarReader(Wake);
        IReadOnlyList<ProgressItem> items = [], shown = [];
        long checkedAt = 0;
        bool woken = true;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            // Olay gelmese de (ör. Explorer yeniden başladı) arada bir bakılır.
            if (woken || items.Count > 0 || Stopwatch.GetElapsedTime(checkedAt) >= Recheck)
            {
                items = taskbar.Read();
                checkedAt = Stopwatch.GetTimestamp();
            }
            if (!items.SequenceEqual(shown))
            {
                shown = items;
                if (ProgressItem.Build(items, n => Texts.Count("count", n)) is { } content)
                    context.Publish(content);
                else
                    context.Remove(ProgressItem.ContentId);
            }
            if (items.Count > 0)
            {
                // Çubuk saniyede onlarca kez değişebilir; ada saniyede bir yenilenir.
                await Task.Delay(Busy, ct).ConfigureAwait(false);
                woken = true;
            }
            else
            {
                woken = await _wake.WaitAsync(Idle, ct).ConfigureAwait(false);
            }
        }
    }

    private void Wake()
    {
        try
        {
            if (_wake.CurrentCount == 0)
                _wake.Release();
        }
        catch (SemaphoreFullException) // İki olay aynı anda geldi.
        {
        }
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
