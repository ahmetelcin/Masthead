using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Games;

public enum GameCommand { Play, Update, Show }

/// <summary>
/// Oyunlar sayfası: pinler, son oynananlar ve güncelleme bekleyenler. Satıra tıklamak oyunu açar, üstünde durmak
/// ayrıntısını gösterir. Mağazaya bağlı değildir; açma işini eklenti yapar.
/// </summary>
/// <param name="module">Eklentinin kimliği.</param>
/// <param name="title">Sayfanın başlığı.</param>
public sealed class GameShelf(string module, string title, GameStore store, GameState state, Func<string, bool> isOn)
{
    public const string PageId = "library", DetailId = "library-game";
    private const string Play = "play:", Peek = "peek:", Pin = "pin:", Update = "update:", Show = "show:", All = "all", Next = "next", Search = "search", Back = "back";
    private const int MaxRows = ContentRules.MaxInboxRows;
    private static readonly IslandIcon Glyph = new("\uE7FC"), Pinned = new("\uE718"), Unpin = new("\uE77A"), Refresh = new("\uE72C");

    private readonly object _gate = new();
    private bool _all, _searching;
    private string _query = "";
    private int _page;
    private string? _peeked;

    /// <param name="recent">Son oynananlardan kaçı gösterilsin.</param>
    /// <param name="week">Bu haftaki oynama süresi.</param>
    public (IslandContent Page, IslandContent? Detail) View(IReadOnlyList<GameInfo> games, int recent, TimeSpan? week, DateTimeOffset now, Func<string, IslandIcon?> icon)
    {
        lock (_gate)
        {
            var named = games.OrderBy(g => g.Name, StringComparer.Create(Language.Culture, ignoreCase: true)).ToArray();
            var shown = _query.Length > 0 ? [.. named.Where(Matches)] : _all ? named : Chosen(named, recent);
            int pages = Math.Max(1, (shown.Length + MaxRows - 1) / MaxRows);
            _page %= pages;
            var rows = shown.Skip(_page * MaxRows).Take(MaxRows).Select(g => Row(g, now, icon)).ToArray();

            List<IslandAction> actions = [];
            if (_all || _query.Length > 0)
            {
                if (pages > 1)
                    actions.Add(new(Next, $"{(_page + 1).ToString(CultureInfo.InvariantCulture)}/{pages.ToString(CultureInfo.InvariantCulture)}", new IslandIcon("\uE72A")));
                actions.Add(new(Back, Texts.Get("action.back"), new IslandIcon("\uE72B"), IconOnly: true));
            }
            else
            {
                actions.Add(new(All, Texts.Get("action.all")));
            }
            actions.Add(new(Search, Texts.Get("action.search"), new IslandIcon("\uE721"), Selected: _query.Length > 0, IconOnly: true));

            string? text = rows.Length == 0 ? _query.Length > 0 ? Texts.Get("list.notFound") : games.Count == 0 ? Texts.Get("list.none") : Texts.Get("list.empty")
                : week is { TotalMinutes: >= 1 } time ? Texts.Format("list.week", ("time", PlayLog.Length(time))) : null;
            var page = new IslandContent(PageId, title, text, Glyph, Actions: actions, PanelOnly: true, Rows: rows.Length == 0 ? null : rows,
                Layout: rows.Length == 0 ? IslandLayout.Auto : IslandLayout.Inbox);
            return (page, Detail(games, now, icon));
        }
    }

    /// <summary>Türkçede Ç ile C ayrı harftir; "corak" yazan da "Çorak"ı bulsun diye ikinci kez dilsiz aranır.</summary>
    private bool Matches(GameInfo game) => new[] { Language.Culture, CultureInfo.InvariantCulture }
        .Any(c => c.CompareInfo.IndexOf(game.Name, _query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);

    private GameInfo[] Chosen(GameInfo[] games, int recent)
    {
        var pins = state.Pins.Select(p => Array.Find(games, g => g.Id == p)).OfType<GameInfo>();
        var last = isOn("recent") ? games.Where(g => g.LastPlayed is not null && !state.Pins.Contains(g.Id)).OrderByDescending(g => g.LastPlayed).Take(recent) : [];
        var updates = isOn("updates") ? games.Where(g => g.NeedsUpdate).OrderByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue) : Enumerable.Empty<GameInfo>();
        return [.. pins.Concat(last).Concat(updates).DistinctBy(g => g.Id).Take(MaxRows)];
    }

    private IslandRow Row(GameInfo game, DateTimeOffset now, Func<string, IslandIcon?> icon) => new(game.Id, game.Name,
        game.NeedsUpdate && isOn("updates") ? Texts.Get("row.update") : game.LastPlayed is { } last ? Phrases.Ago(now - last) : "",
        Icon: icon(game.Id) ?? Glyph, Note: state.Pins.Contains(game.Id) ? Texts.Get("row.pinned") : null, Action: Play + game.Id, Peek: Peek + game.Id);

    private IslandContent? Detail(IReadOnlyList<GameInfo> games, DateTimeOffset now, Func<string, IslandIcon?> icon)
    {
        var companion = new ContentKey(module, PageId);
        if (_searching)
            return new(DetailId, Texts.Get("action.search"), PanelOnly: true, Layout: IslandLayout.Detail, CompanionOf: companion, Reply: new(Search, Texts.Get("search.hint")));
        if (games.FirstOrDefault(g => g.Id == _peeked) is not { } game)
            return null;
        List<string> parts = [];
        if (game.LastPlayed is { } last && now - last >= TimeSpan.FromMinutes(1))
            parts.Add(Texts.Format("game.last", ("ago", Phrases.Ago(now - last))));
        if (game.Total is { TotalMinutes: >= 1 } total)
            parts.Add(Texts.Format("game.total", ("time", PlayLog.Length(total))));
        if (game.Recent is { TotalMinutes: >= 1 } recent)
            parts.Add(Texts.Format("game.recent", ("time", PlayLog.Length(recent))));
        if (game.Size > 0)
            parts.Add(((double)game.Size / (1L << 30)).ToString("0.0", Language.Culture) + " GB");
        bool pinned = state.Pins.Contains(game.Id);
        List<IslandAction> actions = [new(Play + game.Id, Texts.Get("action.play"), new IslandIcon("\uE768"))];
        actions.Add(pinned ? new(Pin + game.Id, Texts.Get("action.unpin"), Unpin) : new(Pin + game.Id, Texts.Get("action.pin"), Pinned));
        if (game.NeedsUpdate && isOn("updates"))
            actions.Add(new(Update + game.Id, Texts.Get("action.update"), Refresh));
        actions.Add(new(Show + game.Id, Texts.Get("action.store"), new IslandIcon("\uE8A7"), IconOnly: true));
        return new(DetailId, game.Name, string.Join(" · ", parts), icon(game.Id) ?? Glyph, Actions: actions, PanelOnly: true,
            Layout: IslandLayout.Detail, CompanionOf: companion, OfRow: game.Id);
    }

    /// <returns>Eklentinin yapacağı iş; sayfanın kendi düğmesiyse <c>null</c>.</returns>
    public (GameCommand Command, string Id)? Action(string action)
    {
        lock (_gate)
        {
            if (action.StartsWith(Play, StringComparison.Ordinal))
                return (GameCommand.Play, action[Play.Length..]);
            if (action.StartsWith(Update, StringComparison.Ordinal))
                return (GameCommand.Update, action[Update.Length..]);
            if (action.StartsWith(Show, StringComparison.Ordinal))
                return (GameCommand.Show, action[Show.Length..]);
            if (action.StartsWith(Peek, StringComparison.Ordinal))
            {
                (_peeked, _searching) = (action[Peek.Length..], false);
            }
            else if (action.StartsWith(Pin, StringComparison.Ordinal))
            {
                string id = action[Pin.Length..];
                lock (state)
                {
                    if (!state.Pins.Remove(id))
                        state.Pins.Add(id);
                    store.Write(state);
                }
            }
            else if (action == All)
            {
                (_all, _page) = (true, 0);
            }
            else if (action == Next)
            {
                _page++;
            }
            else if (action == Back)
            {
                Reset();
            }
            else if (action == Search)
            {
                _searching = !_searching;
            }
            return null;
        }
    }

    public void Reply(string id, string text)
    {
        lock (_gate)
        {
            if (id == Search)
                (_query, _searching, _page, _peeked) = (text.Trim(), false, 0, null);
        }
    }

    /// <summary>Panel kapanınca sayfa baştaki hâline döner.</summary>
    public void Reset()
    {
        lock (_gate)
            (_all, _searching, _query, _page, _peeked) = (false, false, "", 0, null);
    }
}
