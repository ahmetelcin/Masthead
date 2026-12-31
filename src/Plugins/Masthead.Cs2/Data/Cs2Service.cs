using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Masthead.Core.Content;
using Masthead.Core.Modules;

namespace Masthead.Cs2;

/// <summary>Dinleyiciyi, maçın izlenmesini ve adadaki sayfayı yürütür.</summary>
/// <param name="folder">Anahtarın ve maç geçmişinin duracağı klasör.</param>
/// <param name="steamRoot">Steam'in klasörü; bilinmiyorsa <c>null</c>.</param>
public sealed class Cs2Service(string folder, Func<string?> steamRoot, int port, TimeProvider? time = null) : IAsyncDisposable
{
    private const string Connect = "connect", Remove = "remove";
    private static readonly TimeSpan Ticking = TimeSpan.FromSeconds(1), Idle = TimeSpan.FromSeconds(5), Retry = TimeSpan.FromSeconds(30);

    private readonly Lock _gate = new();
    private readonly Cs2Tracker _tracker = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private IIslandContext? _context;
    private GsiServer? _server;
    private readonly Dictionary<string, string> _shown = [];
    private Cs2History? _history;
    private string? _token, _over;
    private volatile bool _failed;
    /// <summary>Yeni bağlanan, sonucu ve yeniden başlatma notunu görsün.</summary>
    private volatile bool _connected;

    public string Id => "cs2";

    /// <summary>Oyunun dosyasından ikonunu okur.</summary>
    public Func<string, IslandIcon?>? ReadIcon { get; init; }

    public int Port => _server?.Port ?? port;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        lock (_gate)
            _history ??= new Cs2History(folder, time ?? TimeProvider.System, message => context.Log(message));
        var own = GsiConfigFile.FindCfgFolder(steamRoot()) is { } cfg ? ReadIcon?.Invoke(Path.GetFullPath(Path.Combine(cfg, "..", "..", "bin", "win64", "cs2.exe"))) : null;
        while (true)
        {
            if (_server is null)
                Listen();
            Cs2Snapshot? view;
            (IslandContent? Page, IslandContent? Detail) past;
            bool confirming;
            lock (_gate)
            {
                view = _tracker.Snapshot(_clock.Elapsed);
                past = _history!.View(context.IsOn);
                confirming = _history.Confirming;
            }
            var page = view is null ? Page() : Cs2View.Match(view, context.IsOn);
            Show(Cs2View.ContentId, page is null ? null : page with { PageIcon = own });
            Show(HistoryView.PageId, past.Page);
            Show(HistoryView.DetailId, past.Detail);
            ShowOverlay(view is not null && context.IsOn("overlay") ? Cs2View.Overlay(view, context.IsOn) : null);
            await _wake.WaitAsync(view?.BombLeft is not null || confirming ? Ticking : _server is null ? Retry : Idle, ct).ConfigureAwait(false);
        }
    }

    private void Listen()
    {
        try
        {
            _token ??= TokenStore.LoadOrCreate(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _context!.Log($"The CS2 key couldn't be saved: {e.GetType().Name}");
            return;
        }
        var server = new GsiServer(port, _token, OnState, e => _context!.Log("The CS2 listener failed", e));
        if (server.Start())
            _server = server;
    }

    private void OnState(GsiState state)
    {
        IReadOnlyList<Cs2Event> events;
        IslandContent? streak;
        lock (_gate)
        {
            events = _tracker.Next(state, _clock.Elapsed);
            streak = _history!.Next(state, _context!.IsOn);
        }
        foreach (var notice in Cs2View.Notices(events, _context!.IsOn))
        {
            // Maç sonucu kaçmasın; ötekiler sonradan anlamsız.
            bool result = notice.Id == "cs2-notice-match";
            _context.Notify(notice, TimeSpan.FromSeconds(result ? 6 : 3), transient: !result);
        }
        if (streak is not null)
            _context.Notify(streak, TimeSpan.FromSeconds(5));
        Wake();
    }

    /// <summary>Maç yokken: bağlan, bekle veya neden olmadığını söyle.</summary>
    private IslandContent? Page()
    {
        if (_token is null)
            return Panel(Texts.Get("page.storage"));
        string? cfg = GsiConfigFile.FindCfgFolder(steamRoot());
        var link = cfg is null ? GsiLink.Missing : GsiConfigFile.Check(cfg, Port, _token);
        var remove = new IslandAction(Remove, Texts.Get("action.remove"));
        if (_server is null)
            return Panel(Texts.Format("page.busy", ("port", port.ToString(CultureInfo.InvariantCulture))), link == GsiLink.Missing ? [] : [remove]);
        if (cfg is null)
            return Panel(Texts.Get("page.missing"));
        if (_failed)
            return Panel(Texts.Get("page.failed"), link == GsiLink.Current ? [remove] : [new IslandAction(Connect, Texts.Get("action.connect"))]);
        return link switch
        {
            GsiLink.Missing => Panel(Texts.Get("page.connect"), new IslandAction(Connect, Texts.Get("action.connect"))),
            GsiLink.Outdated => Panel(Texts.Get("page.outdated"), new IslandAction(Connect, Texts.Get("action.reconnect")), remove),
            _ => _context!.IsOn("waiting") ? Panel(Texts.Get("page.waiting"), remove) with { Setup = false }
                : _connected ? Panel(Texts.Get("page.waiting"), remove) : null,
        };
    }

    private static IslandContent Panel(string text, params IslandAction[] actions) =>
        new(Cs2View.ContentId, Texts.Get("game.name"), text, Cs2View.Icon, Actions: actions.Length > 0 ? actions : null, PanelOnly: true) { Setup = true };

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
            _context!.HideOverlay(Cs2View.OverlayId);
        else
            _context!.ShowOverlay(overlay!);
    }

    public void ChangeSettings() => Wake();

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        if (contentId == HistoryView.PageId)
        {
            lock (_gate)
                _history?.Action(actionId);
            Wake();
            return Task.CompletedTask;
        }
        if (contentId != Cs2View.ContentId || actionId is not (Connect or Remove) || _token is null
            || GsiConfigFile.FindCfgFolder(steamRoot()) is not { } cfg)
            return Task.CompletedTask;
        try
        {
            if (actionId == Remove)
                GsiConfigFile.Remove(cfg);
            else if (_server is not null)
                GsiConfigFile.Install(cfg, Port, _token);
            _failed = false;
            _connected = actionId == Connect;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _failed = true;
            _context?.Log($"The CS2 connection file couldn't be changed: {e.GetType().Name}");
        }
        Wake();
        return Task.CompletedTask;
    }

    /// <summary>Oyun, eklenti gittikten sonra boş adrese yazmayı sürdürmesin.</summary>
    public Task CleanUpAsync()
    {
        if (GsiConfigFile.FindCfgFolder(steamRoot()) is { } cfg)
            GsiConfigFile.Remove(cfg);
        return Task.CompletedTask;
    }

    private void Wake()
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

    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
            await _server.DisposeAsync().ConfigureAwait(false);
    }
}
