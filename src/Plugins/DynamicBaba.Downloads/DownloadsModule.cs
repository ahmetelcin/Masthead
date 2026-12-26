using System.Diagnostics;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Modules;

namespace DynamicBaba.Downloads;

/// <summary>Steam indirmesinin ve görev çubuğunda ilerleme gösteren programların yüzdesi. Süren iş yokken görünmez.</summary>
public sealed class DownloadsModule : IIslandModule
{
    private static readonly TimeSpan Busy = TimeSpan.FromSeconds(1), Idle = TimeSpan.FromSeconds(10), Recheck = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _wake = new(0, 1);

    public string Id => "downloads";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        // Yalnızca denemede: gerçek indirme başlatmadan sahte bir Steam klasörü okunur.
        var steam = new SteamReader(Environment.GetEnvironmentVariable("DYNAMICBABA_STEAM"));
        using var taskbar = new TaskbarReader(Wake);
        IReadOnlyList<ProgressItem> bars = [];
        ProgressItem[] shown = [];
        long checkedAt = 0;
        bool woken = true;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            // Olay gelmese de (ör. Explorer yeniden başladı) arada bir bakılır.
            if (woken || bars.Count > 0 || Stopwatch.GetElapsedTime(checkedAt) >= Recheck)
            {
                bars = taskbar.Read();
                checkedAt = Stopwatch.GetTimestamp();
            }
            ProgressItem[] items = [.. steam.Read(), .. bars];
            if (!items.SequenceEqual(shown))
            {
                shown = items;
                if (ProgressItem.Build(items) is { } content)
                    context.Publish(content);
                else
                    context.Remove(ProgressItem.ContentId);
            }
            if (items.Length > 0)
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
