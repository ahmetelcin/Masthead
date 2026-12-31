using Masthead.Core.Content;
using Masthead.Core.Modules;

namespace Masthead.Performance;

/// <summary>Oyun sonu raporu: okumaları oyuna biriktirir, bitince saklar, bildirir ve sayfasını yayınlar.</summary>
public sealed class GameReporter(ReportStore store)
{
    private readonly SessionTracker _tracker = new();
    private IslandContent? _shown;

    public bool Playing => _tracker.Playing;

    /// <param name="program">Kare çizen programın dosya adı; yalnızca kare hızı varken sorulur.</param>
    public void Step(IIslandContext context, PerformanceReadings? readings, Func<string?> program, TimeSpan now, DateTimeOffset wall)
    {
        if (!context.IsOn("report"))
        {
            _tracker.Reset();
            if (_shown is not null)
                context.Remove(ReportContent.ContentId);
            _shown = null;
            return;
        }
        if (_tracker.Step(readings, readings?.Fps is null ? null : program(), now, wall) is { } finished)
        {
            try
            {
                store.Add(finished);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                context.Log("Cannot save the game report", e);
            }
            if (context.IsOn("report-notice"))
                context.Notify(ReportContent.Notice(finished), TimeSpan.FromSeconds(8));
        }
        var page = ReportContent.Page(store.Last, context.IsOn("report-compare") ? store.Previous : null);
        if (page is not null && !PerformanceContent.Same(_shown, page))
            context.Publish(_shown = page);
    }
}
