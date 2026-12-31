using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Games;
using Masthead.Progress;

namespace Masthead.Steam;

/// <summary>Steam'de inen ve açık olan oyun, kurulu oyunların listesi.</summary>
public sealed class SteamModule : IIslandModule
{
    private static readonly TimeSpan Busy = TimeSpan.FromSeconds(1), Idle = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan LibraryAge = TimeSpan.FromMinutes(1);

    private readonly AfterDownload _after = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly GameShelf _shelf;
    private readonly PlayLog _log;
    private IIslandContext? _context;

    public SteamModule()
    {
        var store = new GameStore(Environment.GetEnvironmentVariable("MASTHEAD_STEAM_DATA")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Masthead", "plugin-data", "steam"));
        var state = store.Read();
        _shelf = new GameShelf(Id, "Steam", store, state, id => _context?.IsOn(id) ?? true);
        _log = new PlayLog(store, state);
    }

    public string Id => "steam";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        // Yalnızca denemede: gerçek indirme başlatmadan sahte bir Steam klasörü okunur.
        var steam = new SteamReader(Environment.GetEnvironmentVariable("MASTHEAD_STEAM"));
        var watch = new GameWatch();
        IslandContent? download = null, game = null, library = null, detail = null, power = null;
        IReadOnlyList<GameInfo> games = [];
        var read = DateTime.MinValue;
        int inside = 0;
        // Kapanan oyunun adı, manifest o an okunamasa da bilinsin.
        (int App, string Name, IslandIcon? Icon)? last = null;
        while (true)
        {
            var now = DateTime.Now;
            var snapshot = steam.Read();
            bool cover = context.IsOn("cover");
            IslandIcon? Icon(int app) => cover ? steam.Icon(app) : null;

            var options = new DownloadOptions(context.IsOn("size"), context.IsOn("estimate"), context.IsOn("speed"),
                context.IsOn("speed-bytes"), context.IsOn("eta"), context.IsOn("open-button"), context.IsOn("after-download") ? _after.Button : null);
            DownloadView[] views = context.IsOn("download")
                ? [.. snapshot.Downloads.Select(v => cover ? v : v with { Icon = null })]
                : [];
            var built = DownloadContent.Build(views, options, now);
            download = Show(download, context.IsOn("bubble") ? built?.InBubble() : built, ProgressItem.ContentId);

            if (context.IsOn("finished"))
            {
                foreach (var finish in snapshot.Finished)
                {
                    if ((!finish.IsSmall || context.IsOn("finished-small")) && steam.Manifest(finish.App) is { } manifest)
                        context.Notify(GameContent.Finished(finish, manifest.Name, Icon(finish.App)));
                }
            }

            var (current, ended, rest) = watch.Update(snapshot.Running, now, snapshot.RunningSince);
            if (ended is { } over && last is { } closed && closed.App == over.App && over.Time >= TimeSpan.FromMinutes(1) && context.IsOn("played-notice"))
                context.Notify(GameContent.Played(closed.Name, closed.Icon, over.Time));
            if (current is { } session && last?.App != session.App)
                last = steam.Manifest(session.App) is { } manifest ? (session.App, manifest.Name, Icon(session.App)) : null;

            IslandContent? page = null;
            if (current is { } open && last is { } known && known.App == open.App)
            {
                var icon = cover ? known.Icon ?? steam.Icon(open.App) : null;
                if (context.IsOn("game"))
                    page = GameContent.Page(known.Name, icon, context.IsOn("playtime") ? open.Time : null);
                if (rest is { } time && context.IsOn("break-reminder"))
                    context.Notify(GameContent.Break(known.Name, icon, time));
            }
            game = Show(game, page, GameContent.PageId);

            if (!context.IsOn("after-download"))
                _after.Cancel();
            var (countdown, notice, run) = _after.Update(snapshot.Downloads.Count > 0, snapshot.Finished.Count > 0, snapshot.Running != 0, now);
            power = Show(power, countdown, AfterDownload.ContentId);
            if (notice is not null)
                context.Notify(notice);
            if (run != PowerAction.None && !Power.Run(run))
                context.Log($"Could not run {run}");

            if (now - read > LibraryAge || now < read || snapshot.Running != inside)
                (games, read, inside) = (steam.Games(), now, snapshot.Running);
            string Name(string id) => games.FirstOrDefault(g => g.Id == id)?.Name ?? id;
            string? playing = snapshot.Running == 0 ? null : snapshot.Running.ToString(CultureInfo.InvariantCulture);
            _log.Update(context.IsOn("week") ? playing : null, now);
            if (context.IsOn("week-notice") && context.IsOn("week") && _log.Summary(now, Name) is { } summary)
                context.Notify(summary, TimeSpan.FromSeconds(8));

            (IslandContent? Page, IslandContent? Detail) view = default;
            if (context.IsOn("library") && (games.Count > 0 || steam.IsFound))
            {
                TimeSpan? week = context.IsOn("week") ? TimeSpan.FromTicks(_log.Week(DateOnly.FromDateTime(now)).Sum(g => g.Time.Ticks)) : null;
                int recent = int.TryParse(context.Choice("recent-count"), CultureInfo.InvariantCulture, out int count) ? count : 5;
                view = _shelf.View(games, recent, week, now, id => int.TryParse(id, CultureInfo.InvariantCulture, out int app) ? Icon(app) : null);
            }
            library = Show(library, view.Page is { } shelf ? shelf with { PageIcon = steam.OwnIcon } : null, GameShelf.PageId);
            detail = Show(detail, view.Detail, GameShelf.DetailId);

            // Düğmeye basılınca beklenmez.
            await _wake.WaitAsync(snapshot.Downloads.Count > 0 || _after.Chosen != PowerAction.None ? Busy : Idle, ct).ConfigureAwait(false);
        }
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        switch (actionId)
        {
            case DownloadContent.OpenAction:
                Open("steam://open/downloads");
                break;
            case AfterDownload.CycleAction:
                _after.Cycle();
                break;
            case AfterDownload.CancelAction:
                _after.Cancel();
                break;
            default:
                if (_shelf.Action(actionId) is { } asked && int.TryParse(asked.Id, NumberStyles.None, CultureInfo.InvariantCulture, out int app))
                {
                    // Güncellemeyi Steam'in kendisi sıraya koyar; indirme sayfasında "şimdi indir" oradadır.
                    Open(asked.Command switch
                    {
                        GameCommand.Play => $"steam://rungameid/{app.ToString(CultureInfo.InvariantCulture)}",
                        GameCommand.Update => "steam://open/downloads",
                        _ => $"steam://nav/games/details/{app.ToString(CultureInfo.InvariantCulture)}",
                    });
                }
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
            _context?.Log("Could not open Steam", e);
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

    public ValueTask DisposeAsync()
    {
        _log.Close(DateTime.Now);
        return ValueTask.CompletedTask;
    }

    private IslandContent? Show(IslandContent? shown, IslandContent? content, string id)
    {
        if (DownloadContent.Same(shown, content))
            return shown;
        if (content is null)
            _context!.Remove(id);
        else
            _context!.Publish(content);
        return content;
    }
}
