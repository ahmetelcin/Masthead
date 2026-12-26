using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Progress;

namespace Masthead.Steam;

/// <summary>Steam'de inen oyun. Süren indirme yokken görünmez.</summary>
public sealed class SteamModule : IIslandModule
{
    private static readonly TimeSpan Busy = TimeSpan.FromSeconds(1), Idle = TimeSpan.FromSeconds(10);

    public string Id => "steam";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        // Yalnızca denemede: gerçek indirme başlatmadan sahte bir Steam klasörü okunur.
        var steam = new SteamReader(Environment.GetEnvironmentVariable("MASTHEAD_STEAM"));
        IReadOnlyList<ProgressItem> shown = [];
        while (true)
        {
            var items = steam.Read();
            if (!items.SequenceEqual(shown))
            {
                shown = items;
                if (ProgressItem.Build(items, n => Texts.Count("count", n)) is { } content)
                    context.Publish(content);
                else
                    context.Remove(ProgressItem.ContentId);
            }
            await Task.Delay(items.Count > 0 ? Busy : Idle, ct).ConfigureAwait(false);
        }
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
