using System.Globalization;
using Masthead.Core.Content;
using Masthead.Games;

namespace Masthead.Tests;

public sealed class GameLibraryTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "masthead-games-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 30, 18, 0, 0, TimeSpan.FromHours(3));

    // 2026-12-30 çarşambadır.
    private static DateTime At(string text) => DateTime.ParseExact(text, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static readonly GameInfo[] Few =
    [
        new("1", "Çorak Topraklar", Now.AddDays(-3)), new("2", "Alpha", Now.AddHours(-2), TimeSpan.FromMinutes(90), TimeSpan.FromMinutes(30), 5L << 30),
        new("3", "Beta", NeedsUpdate: true), new("4", "Gamma"),
    ];

    private static GameInfo[] Many(int count) => [.. Enumerable.Range(1, count).Select(i => new GameInfo($"{i}", $"Game {i:000}"))];

    private (GameShelf Shelf, GameStore Store) Shelf(params string[] off)
    {
        var store = new GameStore(_folder);
        return (new GameShelf("steam", "Steam", store, store.Read(), id => !off.Contains(id)), store);
    }

    private static (IslandContent Page, IslandContent? Detail) View(GameShelf shelf, IReadOnlyList<GameInfo> games, int recent = 5) => shelf.View(games, recent, null, Now, _ => null);

    private static string[] Rows(IslandContent page) => [.. (page.Rows ?? []).Select(r => r.Id)];

    [Fact]
    public void Pins_come_first_then_recent_games_then_updates()
    {
        var (shelf, _) = Shelf();
        Assert.Equal(["2", "1", "3"], Rows(View(shelf, Few).Page));
        Assert.Null(shelf.Action("pin:4"));
        Assert.Null(shelf.Action("pin:1"));
        Assert.Equal(["4", "1", "2", "3"], Rows(View(shelf, Few).Page));
        Assert.Equal(["4", "1", "3"], Rows(View(shelf, Few, recent: 0).Page));
    }

    [Fact]
    public void Lists_can_be_switched_off()
    {
        var (shelf, _) = Shelf("recent", "updates");
        var page = View(shelf, Few).Page;
        Assert.Empty(Rows(page));
        Assert.NotNull(page.Text);
        shelf.Action("pin:3");
        Assert.Equal("", View(shelf, Few).Page.Rows!.Single().Text);
    }

    [Fact]
    public void Pins_survive_a_restart_and_a_removed_game_is_only_hidden()
    {
        var (shelf, _) = Shelf("recent", "updates");
        shelf.Action("pin:4");
        shelf.Action("pin:2");
        shelf.Action("pin:4");
        shelf.Action("pin:1");
        var (again, store) = Shelf("recent", "updates");
        Assert.Equal(["2", "1"], Rows(View(again, Few).Page));
        Assert.Equal(["1"], Rows(View(again, [Few[0]]).Page));
        Assert.Equal(["2", "1"], store.Read().Pins);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"Pins":null}""")]
    [InlineData("""{"Pins":[],"Played":{"2026-12-30":null}}""")]
    public void Broken_file_starts_empty_and_can_be_saved_again(string text)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "games.json"), text);
        var (shelf, store) = Shelf("recent", "updates");
        shelf.Action("pin:2");
        Assert.Equal(["2"], store.Read().Pins);
    }

    [Fact]
    public void Click_starts_the_game_and_pointing_shows_it()
    {
        var (shelf, _) = Shelf();
        var row = View(shelf, Few).Page.Rows![0];
        Assert.Equal((GameCommand.Play, "2"), shelf.Action(row.Action!));
        Assert.Null(View(shelf, Few).Detail);
        Assert.Null(shelf.Action(row.Peek!));
        var detail = View(shelf, Few).Detail!;
        Assert.Equal(("Alpha", "2"), (detail.Title, detail.OfRow));
        Assert.Equal(new ContentKey("steam", GameShelf.PageId), detail.CompanionOf);
        Assert.Contains(5.0.ToString("0.0", Masthead.Core.Languages.Language.Culture) + " GB", detail.Text, StringComparison.Ordinal);
        Assert.Equal(["play:2", "pin:2", "show:2"], detail.Actions!.Select(a => a.Id));
        shelf.Action("peek:3");
        Assert.Contains("update:3", View(shelf, Few).Detail!.Actions!.Select(a => a.Id));
        Assert.Equal((GameCommand.Update, "3"), shelf.Action("update:3"));
        Assert.Equal((GameCommand.Show, "3"), shelf.Action("show:3"));
    }

    [Fact]
    public void All_games_are_paged_alphabetically_and_reset_when_the_panel_closes()
    {
        var (shelf, _) = Shelf();
        var games = Many(50);
        shelf.Action("all");
        var seen = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            seen.AddRange(Rows(View(shelf, games).Page));
            shelf.Action("next");
        }
        Assert.Equal(games.Select(g => g.Id), seen);
        // Son sayfadan sonra başa dönülür.
        Assert.Equal("1", Rows(View(shelf, games).Page)[0]);
        shelf.Action("next");
        // Oyunlar azalınca boş sayfada kalınmaz.
        Assert.Equal(["1", "2"], Rows(View(shelf, Many(2)).Page));
        shelf.Reset();
        Assert.Empty(Rows(View(shelf, games).Page));
    }

    [Fact]
    public void Search_ignores_case_and_accents()
    {
        var (shelf, _) = Shelf();
        shelf.Action("search");
        Assert.Equal("search", View(shelf, Few).Detail!.Reply!.Id);
        shelf.Reply("other", "Alpha");
        Assert.Equal(3, Rows(View(shelf, Few).Page).Length);
        shelf.Reply("search", " corak ");
        var (page, detail) = View(shelf, Few);
        Assert.Equal(["1"], Rows(page));
        Assert.Null(detail);
        shelf.Reply("search", "zzz");
        Assert.NotNull(View(shelf, Few).Page.Text);
        shelf.Action("back");
        Assert.Equal(3, Rows(View(shelf, Few).Page).Length);
    }

    [Fact]
    public void Nothing_is_cut_by_the_island()
    {
        var (shelf, _) = Shelf();
        string id = new('a', 57);
        GameInfo[] games = [new(id, "Name", Now.AddDays(-1), TimeSpan.FromHours(9000), TimeSpan.FromHours(200), 300L << 30, true), .. Many(60)];
        shelf.Action("pin:" + id);
        void Check(IslandContent content)
        {
            var normal = ContentRules.Normalize(content)!;
            Assert.Equal(content.Text, normal.Text);
            Assert.Equal((content.Rows ?? []).Select(r => (r.Id, r.Label, r.Text, r.Note, r.Action, r.Peek)), (normal.Rows ?? []).Select(r => (r.Id, r.Label, r.Text, r.Note, r.Action, r.Peek)));
            Assert.Equal((content.Actions ?? []).Select(a => (a.Id, a.Label)), (normal.Actions ?? []).Select(a => (a.Id, a.Label)));
        }
        shelf.Action("peek:" + id);
        Check(View(shelf, games).Page);
        Check(View(shelf, games).Detail!);
        shelf.Action("all");
        Check(View(shelf, games).Page);
    }

    [Fact]
    public void Played_minutes_are_added_up_without_gaps()
    {
        var store = new GameStore(_folder);
        var log = new PlayLog(store, store.Read());
        var start = At("2026-12-30 10:00:00");
        for (int i = 0; i <= 60; i++)
            log.Update("2", start.AddSeconds(i * 10));
        // Uyku süreye katılmaz, geri giden saat de.
        log.Update("2", start.AddHours(5));
        log.Update("2", start.AddHours(4));
        log.Update(null, start.AddHours(4).AddSeconds(10));
        log.Update(null, start.AddHours(4).AddSeconds(20));
        var (game, time) = Assert.Single(log.Week(new DateOnly(2027, 1, 3)));
        Assert.Equal("2", game);
        Assert.Equal(10 + 1 / 6.0, time.TotalMinutes, 3);
        // Oyun kapanınca yazılmıştır; başka hafta boştur.
        Assert.Equal(time.TotalMinutes, new PlayLog(store, store.Read()).Week(new DateOnly(2026, 12, 28)).Single().Time.TotalMinutes, 3);
        Assert.Empty(log.Week(new DateOnly(2027, 1, 4)));
        Assert.Empty(log.Week(new DateOnly(2026, 12, 27)));
    }

    [Fact]
    public void Closing_the_island_keeps_the_minutes_since_the_last_save()
    {
        var store = new GameStore(_folder);
        var log = new PlayLog(store, store.Read());
        var start = At("2026-12-30 20:00:00");
        for (int i = 0; i <= 3; i++)
            log.Update("730", start.AddMinutes(i));
        log.Close(start.AddMinutes(4));
        Assert.Equal(4, new PlayLog(store, store.Read()).Week(new DateOnly(2026, 12, 30)).Single().Time.TotalMinutes, 3);
    }

    private sealed class Clock : TimeProvider
    {
        public long Now;
        public override long GetTimestamp() => Now;
        public override long TimestampFrequency => 1;
    }

    [Fact]
    public void Missing_icon_is_looked_for_again_and_a_found_one_is_kept()
    {
        var clock = new Clock();
        IslandIcon? there = null;
        int reads = 0;
        var icons = new IconCache<string>(_ => { reads++; return there; }, clock);
        Assert.Null(icons.Get("a"));
        there = new("X");
        Assert.Null(icons.Get("a"));
        Assert.Equal(1, reads);
        clock.Now = 31;
        Assert.Same(there, icons.Get("a"));
        clock.Now = 1000;
        Assert.Same(there, icons.Get("a"));
        Assert.Equal(2, reads);
    }

    private PlayLog Log(GameStore store, DateOnly day, params (string Game, double Minutes)[] played)
    {
        var state = store.Read();
        state.Played[day] = played.ToDictionary(p => p.Game, p => p.Minutes);
        store.Write(state);
        return new PlayLog(store, store.Read());
    }

    [Fact]
    public void Summary_comes_once_on_sunday_evening()
    {
        var store = new GameStore(_folder);
        var log = Log(store, new(2026, 12, 30), ("a", 100), ("b", 30), ("c", 20), ("d", 10));
        Assert.Null(log.Summary(At("2027-01-03 19:59:00"), n => n));
        var content = log.Summary(At("2027-01-03 20:00:00"), n => n.ToUpperInvariant())!;
        Assert.Contains("A ", content.Text, StringComparison.Ordinal);
        Assert.EndsWith("+1", content.Text, StringComparison.Ordinal);
        Assert.Null(log.Summary(At("2027-01-03 21:00:00"), n => n));
        Assert.Null(new PlayLog(store, store.Read()).Summary(At("2027-01-05 09:00:00"), n => n));
    }

    [Fact]
    public void First_game_on_a_sunday_evening_still_gets_its_summary()
    {
        var store = new GameStore(_folder);
        var log = new PlayLog(store, store.Read());
        Assert.Null(log.Summary(At("2027-01-03 20:05:00"), n => n));
        for (var now = At("2027-01-03 20:10:00"); now < At("2027-01-03 21:30:00"); now += TimeSpan.FromMinutes(1))
            log.Update("a", now);
        Assert.NotNull(log.Summary(At("2027-01-03 21:30:00"), n => n));
    }

    [Fact]
    public void Missed_summary_comes_the_next_week_and_an_empty_week_says_nothing()
    {
        var store = new GameStore(_folder);
        var log = Log(store, new(2026, 12, 23), ("a", 100));
        Assert.NotNull(log.Summary(At("2026-12-30 09:00:00"), n => n));
        Assert.Null(log.Summary(At("2027-01-03 20:30:00"), n => n));
    }

    [Fact]
    public void Old_days_are_dropped()
    {
        var store = new GameStore(_folder);
        var log = Log(store, new(2026, 11, 1), ("a", 100));
        log.Update("a", At("2026-12-30 10:00:00"));
        log.Update(null, At("2026-12-30 10:01:00"));
        Assert.Equal([new DateOnly(2026, 12, 30)], store.Read().Played.Keys);
    }

    private static readonly DateTime Zero = At("2026-12-30 10:00:00");

    /// <summary>Saniyede bir çağırır; istenen sonuç çıkınca durur.</summary>
    private static (int Second, PowerAction Run, IslandContent? Notice) Run(AfterDownload after, int from, int to, bool active = false, bool finished = false, bool playing = false)
    {
        for (int i = from; i <= to; i++)
        {
            var (_, notice, run) = after.Update(active, finished && i == from, playing, Zero.AddSeconds(i));
            if (run != PowerAction.None || notice is not null)
                return (i, run, notice);
        }
        return (to, PowerAction.None, null);
    }

    [Fact]
    public void Nothing_happens_unless_chosen()
    {
        var after = new AfterDownload();
        Run(after, 0, 5, active: true);
        Assert.Equal((200, PowerAction.None, null), Run(after, 6, 200, finished: true));
        after.Cycle();
        Assert.Equal(PowerAction.Sleep, after.Chosen);
        after.Cycle();
        Assert.Equal(PowerAction.ShutDown, after.Chosen);
        after.Cycle();
        Assert.Equal(PowerAction.None, after.Chosen);
    }

    [Fact]
    public void Runs_after_a_countdown_and_only_once()
    {
        var after = new AfterDownload();
        after.Cycle();
        Run(after, 0, 100, active: true);
        var first = after.Update(false, true, false, Zero.AddSeconds(101));
        Assert.Contains(first.Countdown!.Actions!, a => a.Id == AfterDownload.CancelAction);
        Assert.Equal((161, PowerAction.Sleep, null), Run(after, 102, 200));
        Assert.Equal((400, PowerAction.None, null), Run(after, 201, 400, finished: true));
    }

    [Fact]
    public void Countdown_can_be_cancelled()
    {
        var after = new AfterDownload();
        after.Cycle();
        Run(after, 0, 5, active: true);
        Run(after, 6, 30, finished: true);
        after.Cancel();
        Assert.Equal((300, PowerAction.None, null), Run(after, 31, 300));
    }

    [Fact]
    public void Stopped_download_open_game_or_a_new_download_keeps_the_pc_on()
    {
        var after = new AfterDownload();
        after.Cycle();
        Run(after, 0, 5, active: true);
        var stopped = Run(after, 6, 400);
        Assert.NotNull(stopped.Notice);
        Assert.Equal(PowerAction.None, after.Chosen);

        after.Cycle();
        Run(after, 401, 410, active: true);
        Assert.NotNull(Run(after, 411, 500, finished: true, playing: true).Notice);
        Assert.Equal(PowerAction.None, after.Chosen);

        after.Cycle();
        Run(after, 501, 510, active: true);
        Run(after, 511, 550, finished: true);
        Assert.Equal((800, PowerAction.None, null), Run(after, 551, 800, active: true));
        // Sonraki de bitince baştan sayılır.
        Assert.Equal((861, PowerAction.Sleep, null), Run(after, 801, 900, finished: true));
    }

    [Fact]
    public void Countdown_does_not_go_on_after_the_pc_slept()
    {
        var after = new AfterDownload();
        after.Cycle();
        Run(after, 0, 5, active: true);
        Run(after, 6, 30, finished: true);
        var woke = after.Update(false, false, false, Zero.AddHours(3));
        Assert.Equal(PowerAction.None, woke.Run);
        Assert.Equal(1, woke.Countdown!.Progress);
    }
}
