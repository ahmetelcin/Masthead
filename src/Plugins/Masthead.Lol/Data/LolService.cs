using System.Diagnostics;
using System.Text.Json;
using Masthead.Core.Content;
using Masthead.Core.Modules;

namespace Masthead.Lol;

/// <summary>Oyunu yoklar, maçı izler ve adadaki sayfaları yürütür.</summary>
/// <param name="fetch">Oyunun yanıtı; maç yoksa <c>null</c>.</param>
/// <param name="folder">Maç geçmişinin klasörü.</param>
public sealed class LolService(Func<CancellationToken, Task<string?>> fetch, string folder, Func<TimeSpan>? clock = null,
    Func<DateTimeOffset>? now = null) : IAsyncDisposable
{
    private static readonly TimeSpan Playing = TimeSpan.FromSeconds(1), Idle = TimeSpan.FromSeconds(5);

    private readonly Func<TimeSpan> _clock = clock ?? Elapsed();
    private readonly LolTracker _tracker = new(now ?? (() => DateTimeOffset.Now));
    private readonly LolHistory _history = new(folder);
    private readonly Dictionary<string, string> _shown = [];
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly Lock _gate = new();
    private IIslandContext? _context;
    private string? _over;

    public string Id => "lol";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        while (true)
            await _wake.WaitAsync(await Poll(context, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
    }

    /// <summary>Bir yoklama.</summary>
    /// <returns>Sonrakine kadar beklenecek süre.</returns>
    public async Task<TimeSpan> Poll(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        var data = LolParser.Parse(await fetch(ct).ConfigureAwait(false));
        lock (_gate)
            return Step(context, data);
    }

    private TimeSpan Step(IIslandContext context, LolData? data)
    {
        var at = _clock();
        if (data is null)
            Record(_tracker.Lost(at));
        else
        {
            var step = _tracker.Next(data, at);
            Record(step.Finished);
            foreach (var notice in LolView.Notices(step.Notices, context.IsOn))
            {
                // Maç sonucu kaçmasın; ötekiler sonradan anlamsız.
                bool result = notice.Id == "lol-notice-match";
                context.Notify(notice, TimeSpan.FromSeconds(result ? 6 : 3), transient: !result);
            }
        }

        var view = _tracker.Snapshot(at);
        Show(LolView.ContentId, view is not null ? LolView.Match(view, context.IsOn) : context.IsOn("waiting") ? LolView.Waiting() : null);
        Show(LolView.HistoryId, context.IsOn("history") ? LolView.History(_history.Matches) : null);
        ShowOverlay(view is not null && context.IsOn("overlay") ? LolView.Overlay(view, context.IsOn) : null);
        return view is null ? Idle : Playing;
    }

    private static Func<TimeSpan> Elapsed()
    {
        var watch = Stopwatch.StartNew();
        return () => watch.Elapsed;
    }

    private void Record(LolMatch? match)
    {
        if (match is not null && _context is { } context && context.IsOn("history") && !_history.Add(match))
            context.Log("The LoL match history couldn't be saved");
    }

    /// <summary>Aynı içerik yeniden yayınlanmaz.</summary>
    private void Show(string id, IslandContent? content)
    {
        string? next = content is null ? null : JsonSerializer.Serialize(content);
        if (next == _shown.GetValueOrDefault(id))
            return;
        if (content is null)
        {
            _shown.Remove(id);
            _context!.Remove(id);
        }
        else
        {
            _shown[id] = next!;
            _context!.Publish(content);
        }
    }

    private void ShowOverlay(IslandOverlay? overlay)
    {
        string? next = overlay is { Rows.Count: > 0 } ? JsonSerializer.Serialize(overlay) : null;
        if (next == _over)
            return;
        _over = next;
        if (next is null)
            _context!.HideOverlay(LolView.OverlayId);
        else
            _context!.ShowOverlay(overlay!);
    }

    public void ChangeSettings()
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

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;

    public ValueTask DisposeAsync()
    {
        lock (_gate)
            Record(_tracker.Lost(_clock(), closing: true));
        return ValueTask.CompletedTask;
    }
}
