using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Masthead.Games;

namespace Masthead.Epic;

/// <summary>Epic Games Launcher'daki oyunlar, süren indirme ve haftanın ücretsiz oyunu.</summary>
public sealed class EpicModule : IIslandModule
{
    private static readonly TimeSpan Busy = TimeSpan.FromSeconds(1), Idle = TimeSpan.FromSeconds(10), LibraryAge = TimeSpan.FromMinutes(1),
        FreeAge = TimeSpan.FromHours(3), FreeRetry = TimeSpan.FromMinutes(15);

    private readonly string _data = Environment.GetEnvironmentVariable("MASTHEAD_EPIC_DATA")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Masthead", "plugin-data", "epic");
    private readonly AfterDownload _after = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly GameShelf _shelf;
    private readonly PlayLog _log;
    private IIslandContext? _context;
    private volatile IReadOnlyList<EpicInstall> _installs = [];
    private volatile IReadOnlyList<FreeGame> _free = [];

    public EpicModule()
    {
        var store = new GameStore(_data);
        var state = store.Read();
        _shelf = new GameShelf(Id, "Epic Games", store, state, id => _context?.IsOn(id) ?? true);
        _log = new PlayLog(store, state);
    }

    public string Id => "epic";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        using var web = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 4 * 1024 * 1024 };
        var epic = EpicReader.Create();
        var own = EpicReader.OwnIcon();
        var downloads = new EpicDownloads(DateTimeOffset.Now);
        var announced = ReadAnnounced();
        IslandContent? library = null, detail = null, progress = null, free = null, power = null;
        IReadOnlyList<GameInfo> games = [];
        DateTime read = DateTime.MinValue, ask = DateTime.MinValue;
        while (true)
        {
            var now = DateTime.Now;
            var finished = downloads.New(epic.Finished());
            if (now - read > LibraryAge || now < read || finished.Count > 0)
                (games, read, _installs) = (epic.Games(), now, epic.Installs);
            string Name(string id) => games.FirstOrDefault(g => g.Id == id)?.Name ?? id;
            IslandIcon? Icon(string id) => context.IsOn("icon") ? epic.Icon(id) : null;
            static string IdOf(string key) => key[(key.LastIndexOf(':') + 1)..];
            string Title(string id) => epic.Titles.GetValueOrDefault(id) ?? Name(id);

            var (count, words) = epic.Queue();
            string[] active = [.. epic.Titles.Keys.Concat(epic.Installs.Select(i => i.Id)).Distinct().Where(id => words.Contains(id) || words.Any(w => w.EndsWith(":" + id, StringComparison.Ordinal))).Take(3)];
            var built = context.IsOn("download") ? EpicDownloads.Content(count, [.. active.Select(Title)], active is [var one] ? Icon(one) : null,
                context.IsOn("after-download") ? _after.Button : null) : null;
            progress = Show(progress, context.IsOn("bubble") ? built?.InBubble() : built, EpicDownloads.PageId);
            foreach (var (key, updated) in finished)
            {
                if (context.IsOn(updated ? "updated-notice" : "installed-notice"))
                    context.Notify(EpicDownloads.Finished(Title(IdOf(key)), updated, Icon(IdOf(key))));
            }

            bool counting = context.IsOn("week");
            var running = counting || _after.Chosen != PowerAction.None ? epic.Running() : null;
            if (!context.IsOn("after-download"))
                _after.Cancel();
            var (countdown, notice, run) = _after.Update(count > 0, finished.Count > 0, running is not null, now);
            power = Show(power, countdown, AfterDownload.ContentId);
            if (notice is not null)
                context.Notify(notice);
            if (run != PowerAction.None && !Power.Run(run))
                context.Log($"Could not run {run}");

            _log.Update(counting ? running?.Id : null, now);
            if (counting && context.IsOn("week-notice") && _log.Summary(now, Name) is { } summary)
                context.Notify(summary, TimeSpan.FromSeconds(8));

            (IslandContent? Page, IslandContent? Detail) view = default;
            if (context.IsOn("library") && games.Count > 0)
            {
                TimeSpan? week = counting ? TimeSpan.FromTicks(_log.Week(DateOnly.FromDateTime(now)).Sum(g => g.Time.Ticks)) : null;
                int recent = int.TryParse(context.Choice("recent-count"), CultureInfo.InvariantCulture, out int chosen) ? chosen : 5;
                view = _shelf.View(games, recent, week, now, Icon);
            }
            library = Show(library, view.Page is { } shelf ? shelf with { PageIcon = own } : null, GameShelf.PageId);
            detail = Show(detail, view.Detail, GameShelf.DetailId);

            bool wanted = context.IsOn("free") || context.IsOn("free-notice");
            if (wanted && (now >= ask || ask - now > FreeAge))
            {
                var fresh = await AskFreeAsync(web, ct).ConfigureAwait(false);
                ask = now + (fresh is null ? FreeRetry : FreeAge);
                _free = fresh ?? _free;
            }
            var owned = epic.Titles.Values.ToHashSet(StringComparer.OrdinalIgnoreCase);
            free = Show(free, context.IsOn("free") ? FreeGames.Content(_free, owned, now) : null, FreeGames.PageId);
            if (context.IsOn("free-notice") && FreeGames.News(_free, owned, announced, now) is { Notice: { } news } found)
            {
                context.Notify(news, TimeSpan.FromSeconds(8));
                announced.UnionWith(found.Ids);
                WriteAnnounced(announced);
            }

            // Düğmeye basılınca beklenmez.
            await _wake.WaitAsync(_after.Chosen != PowerAction.None ? Busy : Idle, ct).ConfigureAwait(false);
        }
    }

    private async Task<IReadOnlyList<FreeGame>?> AskFreeAsync(HttpClient web, CancellationToken ct)
    {
        try
        {
            // Hangi oyunların ücretsiz olduğu ülkeye göre değişir; başka bir şey gönderilmez.
            return FreeGames.Parse(await web.GetStringAsync(FreeGames.Source(Language.Culture.TwoLetterISOLanguageName, RegionInfo.CurrentRegion.TwoLetterISORegionName), ct).ConfigureAwait(false));
        }
        catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException && !ct.IsCancellationRequested)
        {
            return null;
        }
    }

    private string AnnouncedPath => Path.Combine(_data, "free.json");

    private HashSet<string> ReadAnnounced()
    {
        try
        {
            return File.Exists(AnnouncedPath) ? JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(AnnouncedPath)) ?? [] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void WriteAnnounced(HashSet<string> announced)
    {
        try
        {
            Directory.CreateDirectory(_data);
            File.WriteAllText(AnnouncedPath, JsonSerializer.Serialize(announced.TakeLast(100)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _context?.Log("Could not save the announced free games", e);
        }
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        switch (actionId)
        {
            case EpicDownloads.OpenAction:
                Open("com.epicgames.launcher://downloads");
                break;
            case AfterDownload.CycleAction:
                _after.Cycle();
                break;
            case AfterDownload.CancelAction:
                _after.Cancel();
                break;
            case FreeGames.AllAction:
                Open(FreeGames.Link(null));
                break;
            case var _ when actionId.StartsWith(FreeGames.OpenPrefix, StringComparison.Ordinal):
                Open(FreeGames.Link(_free.FirstOrDefault(g => g.Id == actionId[FreeGames.OpenPrefix.Length..])));
                break;
            default:
                if (_shelf.Action(actionId) is { } asked && _installs.FirstOrDefault(i => i.Id == asked.Id) is { } install)
                    Open(asked.Command == GameCommand.Play ? EpicFiles.Link(install) : "com.epicgames.launcher://library");
                break;
        }
        Wake();
        return Task.CompletedTask;
    }

    public Task OnReplyAsync(string contentId, string replyId, string text, CancellationToken ct)
    {
        _shelf.Reply(replyId, text);
        Wake();
        return Task.CompletedTask;
    }

    public Task OnSettingsAsync(CancellationToken ct)
    {
        Wake();
        return Task.CompletedTask;
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        if (!open)
            _shelf.Reset();
        Wake();
        return Task.CompletedTask;
    }

    private void Open(string address)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            _context?.Log("Could not open Epic Games", e);
        }
    }

    private void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Zaten uyandırıldı.
        }
    }

    private IslandContent? Show(IslandContent? shown, IslandContent? content, string id)
    {
        if (JsonSerializer.Serialize(shown) == JsonSerializer.Serialize(content))
            return shown;
        if (content is null)
            _context!.Remove(id);
        else
            _context!.Publish(content);
        return content;
    }

    public ValueTask DisposeAsync()
    {
        _log.Close(DateTime.Now);
        return ValueTask.CompletedTask;
    }
}
