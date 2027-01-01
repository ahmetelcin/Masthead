using System.Net;
using System.Net.Sockets;
using System.Text;
using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Cs2;

namespace Masthead.Tests;

[Collection("language")]
public sealed class Cs2PluginTests : IDisposable
{
    private const string Me = "100", Other = "200", Token = "test-token";
    private readonly string _root = Directory.CreateTempSubdirectory("ada-cs2").FullName;

    public void Dispose()
    {
        LanguageTests.UseTurkish();
        Directory.Delete(_root, recursive: true);
    }

    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    /// <summary>Uydurma GSI iletisi; oyunun oyuncuya gönderdiği bloklar.</summary>
    private static string Json(string? map = "de_mirage", string mapPhase = "live", int round = 3, string phase = "live", string? bomb = null,
        string? win = null, string player = Me, string team = "CT", int health = 100, int kills = 0, int roundKills = 0, int hs = 0,
        int deaths = 0, int assists = 0, int mvps = 0, int ct = 2, int t = 1, string token = Token, int app = 730, string mode = "competitive", int score = 20)
    {
        string mapBlock = map is null ? "" : $$$"""
            "map":{"name":"{{{map}}}","phase":"{{{mapPhase}}}","round":{{{round}}},"mode":"{{{mode}}}",
              "team_ct":{"score":{{{ct}}},"consecutive_round_losses":2},"team_t":{"score":{{{t}}},"consecutive_round_losses":0}},
            "round":{"phase":"{{{phase}}}"{{{(bomb is null ? "" : $",\"bomb\":\"{bomb}\"")}}}{{{(win is null ? "" : $",\"win_team\":\"{win}\"")}}}},
            """;
        return $$$$"""
            {"provider":{"appid":{{{{app}}}},"steamid":"{{{{Me}}}}"},{{{{mapBlock}}}}
             "player":{"steamid":"{{{{player}}}}","activity":"playing","team":"{{{{team}}}}",
              "state":{"health":{{{{health}}}},"armor":87,"helmet":true,"money":4250,"round_kills":{{{{roundKills}}}},"round_killhs":{{{{hs}}}},"round_totaldmg":143,"equip_value":5700,"defusekit":true},
              "match_stats":{"kills":{{{{kills}}}},"assists":{{{{assists}}}},"deaths":{{{{deaths}}}},"mvps":{{{{mvps}}}},"score":{{{{score}}}}},
              "weapons":{"weapon_0":{"name":"weapon_knife","type":"Knife","state":"holstered"},
               "weapon_1":{"name":"weapon_ak47","type":"Rifle","state":"active","ammo_clip":24,"ammo_clip_max":30,"ammo_reserve":90},
               "weapon_2":{"name":"weapon_flashbang","type":"Grenade","state":"holstered","ammo_reserve":2},
               "weapon_3":{"name":"weapon_smokegrenade","type":"Grenade","state":"holstered","ammo_reserve":1}}},
             "auth":{"token":"{{{{token}}}}"}}
            """;
    }

    private static GsiState Read(string json)
    {
        Assert.Equal(GsiError.None, GsiParser.Parse(json, Token, out var state));
        return state!;
    }

    private static (Cs2Tracker Tracker, Func<string, double, IReadOnlyList<Cs2Event>> Feed) Tracker()
    {
        var tracker = new Cs2Tracker();
        return (tracker, (json, at) => tracker.Next(Read(json), At(at)));
    }

    private static Cs2EventKind[] Kinds(IReadOnlyList<Cs2Event> events) => [.. events.Select(e => e.Kind)];

    [Fact]
    public void Parser_reads_what_the_game_sends()
    {
        var s = Read(Json(kills: 5));
        Assert.Equal(("de_mirage", 3, "live", 2, 1), (s.Map, s.Round, s.RoundPhase, s.ScoreCT, s.ScoreT));
        Assert.Equal((100, 87, true, 4250, 5), (s.Health, s.Armor, s.Helmet, s.Money, s.Kills));
        Assert.Equal(4, s.Weapons.Count);
        Assert.False(s.Spectating);
    }

    [Theory]
    [InlineData("not json", GsiError.Invalid)]
    [InlineData("[1]", GsiError.Invalid)]
    [InlineData("{}", GsiError.Token)]
    [InlineData("""{"auth":{"token":"wrong"}}""", GsiError.Token)]
    [InlineData("""{"auth":{"token":"test-token"},"provider":{"appid":570}}""", GsiError.Game)]
    public void Parser_refuses(string json, GsiError expected) => Assert.Equal(expected, GsiParser.Parse(json, Token, out _));

    [Fact]
    public void Parser_skips_values_of_the_wrong_kind()
    {
        var s = Read("""{"auth":{"token":"test-token"},"map":5,"player":{"state":{"health":"x","money":1e99},"weapons":{"weapon_0":3}}}""");
        Assert.Equal((null, null, null), (s.Map, s.Health, s.Money));
        Assert.Empty(s.Weapons);
    }

    [Fact]
    public void The_first_message_of_a_map_and_warmup_are_quiet()
    {
        var (_, feed) = Tracker();
        Assert.Empty(feed(Json(kills: 3, bomb: "planted"), 0));
        Assert.Empty(feed(Json(map: "de_nuke", kills: 9), 1));
        Assert.Empty(feed(Json(map: "de_nuke", mapPhase: "warmup", kills: 10), 2));
    }

    [Fact]
    public void Own_kills_assists_deaths_and_mvps_are_events()
    {
        var (_, feed) = Tracker();
        feed(Json(), 0);
        var kill = Assert.Single(feed(Json(kills: 1, roundKills: 1, hs: 1), 1));
        Assert.Equal((Cs2EventKind.Kill, true), (kill.Kind, kill.Headshot));
        Assert.Equal([Cs2EventKind.Kill], Kinds(feed(Json(kills: 2, roundKills: 2, hs: 1), 2)));
        Assert.Equal([Cs2EventKind.Kill, Cs2EventKind.MultiKill], Kinds(feed(Json(kills: 3, roundKills: 3, hs: 1), 3)));
        Assert.Equal([Cs2EventKind.Assist, Cs2EventKind.Mvp], Kinds(feed(Json(kills: 3, roundKills: 3, hs: 1, assists: 1, mvps: 1), 4)));
        Assert.Equal([Cs2EventKind.LowHealth], Kinds(feed(Json(kills: 3, roundKills: 3, hs: 1, assists: 1, mvps: 1, health: 12), 5)));
        Assert.Equal([Cs2EventKind.Death], Kinds(feed(Json(kills: 3, roundKills: 3, assists: 1, mvps: 1, health: 0, deaths: 1), 6)));
    }

    [Fact]
    public void A_spectated_teammate_is_never_counted_as_the_player()
    {
        var (tracker, feed) = Tracker();
        feed(Json(), 0);
        Assert.Equal([Cs2EventKind.Death], Kinds(feed(Json(player: Other, kills: 20, health: 55), 1)));
        Assert.Empty(feed(Json(player: Other, kills: 21, roundKills: 4, health: 5), 2));
        var view = tracker.Snapshot(At(2))!;
        Assert.True(view.Dead);
        Assert.Equal(0, view.Own!.Kills);
    }

    [Fact]
    public void The_bomb_countdown_starts_when_the_planted_state_arrives_and_stops_with_it()
    {
        var (tracker, feed) = Tracker();
        feed(Json(), 0);
        Assert.Equal([Cs2EventKind.BombPlanted], Kinds(feed(Json(bomb: "planted"), 10)));
        Assert.Equal(At(30), tracker.Snapshot(At(20))!.BombLeft);
        feed(Json(bomb: "planted"), 25);
        Assert.Equal(At(20), tracker.Snapshot(At(30))!.BombLeft);
        feed(Json(bomb: "planted"), 40);
        Assert.Null(tracker.Snapshot(At(51))!.BombLeft);
        Assert.Equal([Cs2EventKind.BombDefused, Cs2EventKind.RoundWon], Kinds(feed(Json(phase: "over", bomb: "defused", win: "CT"), 52)));
        Assert.Null(tracker.Snapshot(At(52))!.BombLeft);
    }

    [Theory]
    [InlineData("exploded", "over")]
    [InlineData(null, "over")]
    [InlineData(null, "freezetime")]
    public void The_countdown_stops_on_explosion_and_round_end(string? bomb, string phase)
    {
        var (tracker, feed) = Tracker();
        feed(Json(), 0);
        feed(Json(bomb: "planted"), 10);
        feed(Json(bomb: bomb, phase: phase), 12);
        Assert.Null(tracker.Snapshot(At(12))!.BombLeft);
    }

    [Fact]
    public void A_bomb_that_was_already_planted_has_no_countdown()
    {
        var (tracker, feed) = Tracker();
        feed(Json(bomb: "planted"), 0);
        var view = tracker.Snapshot(At(1))!;
        Assert.Null(view.BombLeft);
        Assert.Equal("planted", view.State.Bomb);
    }

    [Fact]
    public void Halftime_and_the_match_result_are_judged_for_the_own_team()
    {
        var (_, feed) = Tracker();
        feed(Json(), 0);
        Assert.Equal([Cs2EventKind.Halftime], Kinds(feed(Json(mapPhase: "intermission", phase: "over"), 1)));
        feed(Json(team: "T", ct: 5, t: 12), 2);
        Assert.Equal([Cs2EventKind.MatchWon], Kinds(feed(Json(mapPhase: "gameover", phase: "over", team: "T", ct: 5, t: 13), 3)));
    }

    [Fact]
    public void Leaving_the_match_or_silence_forgets_it()
    {
        var (tracker, feed) = Tracker();
        feed(Json(), 0);
        Assert.NotNull(tracker.Snapshot(At(24)));
        Assert.Null(tracker.Snapshot(At(26)));
        feed(Json(), 30);
        feed(Json(map: null), 31);
        Assert.Null(tracker.Snapshot(At(31)));
    }

    private static Cs2Snapshot Shown(params string[] messages)
    {
        var (tracker, feed) = Tracker();
        for (int i = 0; i < messages.Length; i++)
            feed(messages[i], i);
        return tracker.Snapshot(At(messages.Length - 1 + 8))!;
    }

    [Fact]
    public void Rows_fit_the_overlay_and_say_that_the_countdown_is_approximate()
    {
        UseEnglish();
        var overlay = Cs2View.Overlay(Shown(Json(), Json(bomb: "planted", kills: 3, roundKills: 2, hs: 1, deaths: 1)), _ => true);
        Assert.InRange(overlay.Rows.Count, 1, ContentRules.MaxRows);
        Assert.All(overlay.Rows, r => Assert.InRange(r.Text.Length, 1, ContentRules.MaxRowText));
        Assert.All(overlay.Rows, r => Assert.InRange(r.Label.Length, 1, ContentRules.MaxLabel));
        var text = overlay.Rows.ToDictionary(r => r.Id, r => r.Text);
        Assert.Equal("2 : 1 (CT)", text["score"]);
        Assert.Equal("Bomb planted · ~32 s", text["round"]);
        Assert.Equal("100 HP · 87 armor + helmet", text["health"]);
        Assert.Equal("$4250 · gear $5700 · kit", text["money"]);
        Assert.Equal("24/30 · 90", text["weapon"]);
        Assert.Equal("Flash x2, Smoke", text["grenades"]);
        Assert.Equal("3 / 1 / 0", text["kda"]);
        Assert.Equal("2 kills (1 HS) · 143 dmg", text["round-stats"]);
    }

    [Fact]
    public void Each_switch_hides_its_row()
    {
        UseEnglish();
        var view = Shown(Json(), Json(bomb: "planted"));
        foreach (string id in new[] { "score", "health", "money", "weapon", "grenades", "kda", "round-stats" })
            Assert.DoesNotContain(Cs2View.Overlay(view, s => s != id).Rows, r => r.Id == id);
        Assert.Equal("Round 4", Cs2View.Overlay(view, s => s != "bomb").Rows.Single(r => r.Id == "round").Text);
        Assert.Equal("Bomb planted", Cs2View.Overlay(view, s => s != "bomb-countdown").Rows.Single(r => r.Id == "round").Text);
        Assert.Null(Cs2View.Overlay(view, s => s != "loss-streak").Rows.Single(r => r.Id == "score").Note);
        Assert.Equal("Counter-Strike 2", Cs2View.Match(view, s => s != "map").Title);
        Assert.Equal("Mirage", Cs2View.Match(view, _ => true).Title);
        Assert.Empty(Cs2View.Overlay(view, _ => false).Rows);
    }

    [Fact]
    public void A_dead_player_shows_no_health_or_weapon_of_someone_else()
    {
        UseEnglish();
        var rows = Cs2View.Overlay(Shown(Json(), Json(player: Other)), _ => true).Rows;
        Assert.Equal("Dead", rows.Single(r => r.Id == "health").Text);
        Assert.DoesNotContain(rows, r => r.Id is "weapon" or "grenades");
    }

    [Fact]
    public void Notices_follow_their_switches()
    {
        UseEnglish();
        Cs2Event[] events = [new(Cs2EventKind.Kill), new(Cs2EventKind.MultiKill, 3)];
        Assert.Equal("Triple kill", Assert.Single(Cs2View.Notices(events, _ => true)).Title);
        Assert.Equal("Kill", Assert.Single(Cs2View.Notices(events, s => s != "notice-multikill")).Title);
        Assert.All(Enum.GetValues<Cs2EventKind>(), k => Assert.Single(Cs2View.Notices([new(k, 5)], _ => true)));
        Assert.All(Enum.GetValues<Cs2EventKind>(), k => Assert.Empty(Cs2View.Notices([new(k, 5)], _ => false)));
    }

    private static void UseEnglish() => Masthead.Core.Languages.Language.Use("en", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Uydurma Steam kitaplığı; CS2 ikinci kitaplıkta.</summary>
    private (string Steam, string Cfg) FakeSteam()
    {
        string steam = Path.Combine(_root, "steam"), library = Path.Combine(_root, "lib");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        string cfg = Directory.CreateDirectory(Path.Combine(library, "steamapps", "common", "CS Two", "game", "csgo", "cfg")).FullName;
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            $$"""
            "libraryfolders" { "0" { "path" "{{steam.Replace("\\", "\\\\", StringComparison.Ordinal)}}" "apps" { } }
              "1" { "path" "{{library.Replace("\\", "\\\\", StringComparison.Ordinal)}}" "apps" { "730" "1" } } }
            """);
        File.WriteAllText(Path.Combine(library, "steamapps", "appmanifest_730.acf"), "\"AppState\" { \"installdir\" \"CS Two\" }");
        return (steam, cfg);
    }

    [Fact]
    public void Connect_writes_only_our_file_and_remove_deletes_only_it()
    {
        var (steam, cfg) = FakeSteam();
        File.WriteAllText(Path.Combine(cfg, "gamestate_integration_cues.cfg"), "cues");
        File.WriteAllText(Path.Combine(cfg, "gamestate_integration_steelseries.cfg"), "ss");
        Assert.Equal(cfg, GsiConfigFile.FindCfgFolder(steam));
        Assert.Equal(GsiLink.Missing, GsiConfigFile.Check(cfg, 47930, Token));

        GsiConfigFile.Install(cfg, 47930, Token);
        Assert.Equal(GsiLink.Current, GsiConfigFile.Check(cfg, 47930, Token));
        Assert.Equal(GsiLink.Outdated, GsiConfigFile.Check(cfg, 47930, "other"));
        string written = File.ReadAllText(Path.Combine(cfg, "gamestate_integration_masthead.cfg"));
        Assert.Contains("http://127.0.0.1:47930/", written, StringComparison.Ordinal);
        Assert.DoesNotContain("allplayers", written, StringComparison.Ordinal);
        Assert.Equal(3, Directory.GetFiles(cfg).Length);

        GsiConfigFile.Remove(cfg);
        Assert.Equal(["gamestate_integration_cues.cfg", "gamestate_integration_steelseries.cfg"],
            Directory.GetFiles(cfg).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("cues", File.ReadAllText(Path.Combine(cfg, "gamestate_integration_cues.cfg")));
    }

    [Fact]
    public async Task Removing_the_plugin_removes_only_its_own_file()
    {
        var (steam, cfg) = FakeSteam();
        File.WriteAllText(Path.Combine(cfg, "gamestate_integration_cues.cfg"), "cues");
        GsiConfigFile.Install(cfg, 47930, Token);
        await using var service = new Cs2Service(_root, () => steam, 0);
        await service.CleanUpAsync();
        Assert.Equal(["gamestate_integration_cues.cfg"], Directory.GetFiles(cfg).Select(Path.GetFileName));
        await service.CleanUpAsync();
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    public void Game_folder_cannot_lead_out_of_the_library(string folder)
    {
        var (steam, _) = FakeSteam();
        foreach (string manifest in Directory.GetFiles(_root, "appmanifest_730.acf", SearchOption.AllDirectories))
        {
            File.WriteAllText(manifest, $"\"AppState\" {{ \"installdir\" \"{folder}\" }}");
            string outside = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest)!, "common", folder, "game", "csgo", "cfg"));
            Directory.CreateDirectory(outside);
        }
        Assert.Null(GsiConfigFile.FindCfgFolder(steam));
    }

    [Fact]
    public void Cs2_is_not_found_without_it()
    {
        Assert.Null(GsiConfigFile.FindCfgFolder(null));
        Assert.Null(GsiConfigFile.FindCfgFolder(_root));
    }

    [Fact]
    public void The_token_is_random_and_kept()
    {
        string first = TokenStore.LoadOrCreate(Path.Combine(_root, "a"));
        Assert.Equal(first, TokenStore.LoadOrCreate(Path.Combine(_root, "a")));
        Assert.NotEqual(first, TokenStore.LoadOrCreate(Path.Combine(_root, "b")));
        Assert.True(first.Length >= 40);
        File.WriteAllText(Path.Combine(_root, "a", "token"), "\"}{ broken");
        Assert.True(TokenStore.LoadOrCreate(Path.Combine(_root, "a")).Length >= 40);
    }

    private static async Task<string> Send(int port, string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.UTF8.GetBytes(request));
        var buffer = new byte[256];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        int read = await stream.ReadAsync(buffer, timeout.Token);
        return Encoding.ASCII.GetString(buffer, 0, read).Split("\r\n")[0];
    }

    private static string Post(string body) => $"POST / HTTP/1.1\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}";

    [Fact]
    public async Task The_listener_takes_only_messages_with_the_token()
    {
        var got = new List<GsiState>();
        await using var server = new GsiServer(0, Token, got.Add);
        Assert.True(server.Start());
        Assert.Equal("HTTP/1.1 200 OK", await Send(server.Port, Post(Json())));
        Assert.Equal("HTTP/1.1 401 Unauthorized", await Send(server.Port, Post(Json(token: "x"))));
        Assert.Equal("HTTP/1.1 400 Bad Request", await Send(server.Port, Post("nope")));
        Assert.Equal("HTTP/1.1 405 Method Not Allowed", await Send(server.Port, "GET / HTTP/1.1\r\n\r\n"));
        Assert.Equal("HTTP/1.1 413 Payload Too Large", await Send(server.Port, $"POST / HTTP/1.1\r\nContent-Length: {256 * 1024 + 1}\r\n\r\n"));
        Assert.Single(got);

        using var second = new TaskDisposer(new GsiServer(server.Port, Token, _ => { }));
        Assert.False(second.Server.Start());
    }

    private sealed class TaskDisposer(GsiServer server) : IDisposable
    {
        public GsiServer Server => server;

        public void Dispose() => server.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private sealed class Island : IIslandContext
    {
        private readonly Lock _lock = new();
        private readonly Dictionary<string, IslandContent> _contents = [];

        public List<IslandContent> Notices { get; } = [];

        public IslandOverlay? Overlay { get; private set; }

        public void ShowOverlay(IslandOverlay overlay) => Overlay = overlay;

        public void HideOverlay(string id) => Overlay = null;

        public IslandContent? Content => Find(Cs2View.ContentId);

        public IslandContent? Find(string id) { lock (_lock) return _contents.GetValueOrDefault(id); }

        public void Publish(IslandContent content) { lock (_lock) _contents[content.Id] = content; }

        public void Remove(string contentId) { lock (_lock) _contents.Remove(contentId); }

        public void Notify(IslandContent content, TimeSpan? duration = null, bool transient = false, bool dropWhenHidden = false)
        {
            lock (_lock)
                Notices.Add(content);
        }

        public void Log(string message, Exception? error = null) { }

        public async Task<IslandContent> Until(Func<IslandContent, bool> ready)
        {
            for (int i = 0; i < 200; i++, await Task.Delay(50))
                if (Content is { } content && ready(content))
                    return content;
            throw new TimeoutException(Content?.Text);
        }
    }

    [Fact]
    public async Task The_plugin_connects_shows_a_match_and_disconnects()
    {
        var (steam, cfg) = FakeSteam();
        var island = new Island();
        string data = Path.Combine(_root, "data");
        await using var service = new Cs2Service(data, () => steam, 0);
        using var stop = new CancellationTokenSource();
        var run = service.StartAsync(island, stop.Token);

        var page = await island.Until(c => c.Actions is { Count: > 0 });
        Assert.True(page.PanelOnly);
        Assert.Empty(Directory.GetFiles(cfg));
        await service.OnActionAsync(page.Id, "connect", stop.Token);
        await island.Until(c => c.Actions is [{ Id: "remove" }]);
        Assert.Single(Directory.GetFiles(cfg));

        string token = TokenStore.LoadOrCreate(data);
        await Send(service.Port, Post(Json(token: token)));
        await island.Until(c => c.Rows is { Count: > 0 } && !c.PanelOnly && island.Overlay is { Id: "match", OnlyInGame: true });
        await Send(service.Port, Post(Json(token: token, mapPhase: "gameover", phase: "over", ct: 13)));
        await island.Until(_ => island.Notices.Count == 1);
        await Send(service.Port, Post(Json(token: token, map: null)));
        page = await island.Until(c => c.PanelOnly && island.Overlay is null);

        await service.OnActionAsync(page.Id, "remove", stop.Token);
        await island.Until(c => c.Actions is [{ Id: "connect" }]);
        Assert.Empty(Directory.GetFiles(cfg));
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task A_taken_port_is_said_in_the_island()
    {
        var (steam, _) = FakeSteam();
        var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        try
        {
            var island = new Island();
            int port = ((IPEndPoint)taken.LocalEndpoint).Port;
            await using var service = new Cs2Service(Path.Combine(_root, "data"), () => steam, port);
            using var stop = new CancellationTokenSource();
            var run = service.StartAsync(island, stop.Token);
            var page = await island.Until(c => c.Text is not null);
            Assert.Contains(port.ToString(System.Globalization.CultureInfo.InvariantCulture), page.Text, StringComparison.Ordinal);
            await stop.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        }
        finally
        {
            taken.Stop();
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Pass(double seconds) => _now = _now.AddSeconds(seconds);
    }

    private readonly ManualTime _time = new();
    private readonly HashSet<string> _off = [];

    private string Data => Path.Combine(_root, "history");

    private Cs2History History() => new(Data, _time);

    private IslandContent? Feed(Cs2History history, string json, double after = 1)
    {
        _time.Pass(after);
        return history.Next(Read(json), id => !_off.Contains(id));
    }

    private (IslandContent? Page, IslandContent? Detail) View(Cs2History history) => history.View(id => !_off.Contains(id));

    private static string Over(int ct, int t, string team = "CT", int kills = 10, string player = Me, string map = "de_mirage") =>
        Json(map: map, mapPhase: "gameover", phase: "over", ct: ct, t: t, team: team, kills: kills, deaths: 5, player: player);

    /// <summary>Baştan sona oynanan bir maç.</summary>
    private IslandContent? Play(Cs2History history, int own, int enemy, int kills = 10, string map = "de_mirage")
    {
        Feed(history, Json(map: map, ct: 0, t: 0));
        return Feed(history, Over(own, enemy, kills: kills, map: map), 60);
    }

    [Theory]
    [InlineData(13, 7, MatchResult.Win)]
    [InlineData(7, 13, MatchResult.Loss)]
    [InlineData(15, 15, MatchResult.Draw)]
    public void A_finished_match_is_saved_once_from_the_own_side_after_halftime(int own, int enemy, MatchResult result)
    {
        var history = History();
        Feed(history, Json(ct: 0, t: 0));
        Feed(history, Json(ct: 8, t: 4, kills: 6, deaths: 3));
        Feed(history, Json(mapPhase: "intermission", phase: "over", ct: 8, t: 4, kills: 6, deaths: 3));
        Feed(history, Json(team: "T", ct: 4, t: 8, kills: 6, deaths: 3));
        for (int i = 0; i < 3; i++)
            Feed(history, Json(mapPhase: "gameover", phase: "over", team: "T", ct: enemy, t: own, kills: 21, deaths: 14, assists: 4, mvps: 3), 100);
        var match = Assert.Single(history.Matches);
        Assert.Equal(new MatchEntry("de_mirage", "competitive", own, enemy, result, 21, 14, 4, 3, 20, match.At, 103), match);
    }

    [Fact]
    public void Halftime_while_watching_a_teammate_keeps_the_own_side()
    {
        var history = History();
        Feed(history, Json(ct: 0, t: 0));
        Feed(history, Json(ct: 8, t: 4, kills: 6));
        Feed(history, Json(player: Other, mapPhase: "intermission", ct: 4, t: 8, kills: 30));
        Feed(history, Json(player: Other, mapPhase: "gameover", team: "T", ct: 7, t: 13, kills: 30));
        var match = Assert.Single(history.Matches);
        Assert.Equal((13, 7, MatchResult.Win, 6), (match.Own, match.Enemy, match.Result, match.Kills));
    }

    [Fact]
    public void Watching_a_teammate_at_the_end_saves_only_the_own_numbers()
    {
        var history = History();
        Feed(history, Json(ct: 0, t: 0));
        Feed(history, Json(ct: 12, t: 9, kills: 8, deaths: 12, assists: 2, score: 19));
        Feed(history, Json(player: Other, ct: 12, t: 9, kills: 40, deaths: 1, mvps: 9, score: 90));
        Feed(history, Over(13, 9, player: Other, kills: 40));
        var match = Assert.Single(history.Matches);
        Assert.Equal((MatchResult.Win, 8, 12, 2, 0, 19), (match.Result, match.Kills, match.Deaths, match.Assists, match.Mvps, match.Score));
        string file = File.ReadAllText(Path.Combine(Data, MatchStore.FileName));
        Assert.DoesNotContain("steam", file, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Menu_warmup_spectators_and_deathmatch_save_nothing()
    {
        var history = History();
        Feed(history, Json(map: null));
        Feed(history, Json(mapPhase: "warmup", kills: 20, ct: 9, t: 9));
        Feed(history, Json(map: null));
        // GOTV ve baskasinin kaydi: oyuncu blogu hic kullanicinin degil.
        Feed(history, Json(player: Other, ct: 0, t: 0));
        Feed(history, Json(player: Other, ct: 9, t: 5));
        Feed(history, Over(13, 5, player: Other));
        Feed(history, Json(map: null));
        Feed(history, Json(mode: "deathmatch", ct: 0, t: 0));
        Feed(history, Json(mode: "deathmatch", mapPhase: "gameover", ct: 0, t: 0, kills: 30));
        Assert.Empty(history.Matches);
        Assert.False(File.Exists(Path.Combine(Data, MatchStore.FileName)));
    }

    [Fact]
    public void Watching_the_same_match_again_does_not_save_it_twice()
    {
        var history = History();
        Play(history, 13, 7);
        Feed(history, Json(map: null));
        Play(history, 13, 7);
        Assert.Single(history.Matches);
    }

    [Theory]
    [InlineData(2, 2, 0)]
    [InlineData(2, 3, 1)]
    public void A_match_left_early_is_kept_only_after_five_rounds(int ct, int t, int saved)
    {
        foreach (string next in new[] { Json(map: null), Json(map: "de_nuke", ct: 0, t: 0), Json(mode: "casual"), Json(mapPhase: "warmup", ct: 0, t: 0), Json(ct: 0, t: 0) })
        {
            var history = History();
            history.Action(HistoryView.ClearAction);
            history.Action(HistoryView.ClearAction);
            Feed(history, Json(ct: ct, t: t, kills: 4));
            Feed(history, next);
            Feed(history, next);
            Assert.Equal(saved, history.Matches.Count);
            Assert.All(history.Matches, m => Assert.Equal((MatchResult.Left, 4, (int?)null), (m.Result, m.Kills, m.Seconds)));
        }
    }

    [Fact]
    public void The_streak_skips_left_matches_and_a_draw_ends_it()
    {
        UseEnglish();
        var history = History();
        Assert.Null(Play(history, 13, 1, kills: 1));
        Assert.Equal("2 wins in a row", Play(history, 13, 2, kills: 2)!.Title);
        Feed(history, Json(ct: 0, t: 0));
        Feed(history, Json(ct: 3, t: 3));
        Assert.Null(Feed(history, Json(map: null)));
        Assert.Equal("3 wins in a row", Play(history, 13, 3, kills: 3)!.Title);
        Assert.Equal((MatchResult.Win, 3), MatchStore.Streak(history.Matches));
        Assert.StartsWith("3 W · 0 L · 3 wins in a row · K/D ", View(history).Page!.Text, StringComparison.Ordinal);
        Assert.Null(Play(history, 15, 15, kills: 4));
        Assert.Equal(0, MatchStore.Streak(history.Matches).Count);
        Assert.Null(Play(history, 1, 13, kills: 5));
        Assert.Equal("2 losses in a row", Play(history, 2, 13, kills: 6)!.Title);
    }

    [Fact]
    public void The_history_page_shows_eight_matches_totals_and_the_chosen_one()
    {
        UseEnglish();
        var history = History();
        Assert.Equal((null, null), View(history));
        for (int i = 0; i < 10; i++)
            Play(history, 13, i);
        var (page, detail) = View(history);
        Assert.True(page!.PanelOnly);
        Assert.Equal(IslandLayout.Inbox, page.Layout);
        Assert.Equal(ContentRules.MaxRows, ContentRules.Normalize(page)!.Rows!.Count);
        Assert.Equal(("Mirage", "13 : 9", "W · 10/5/0 · now"), (page.Rows![0].Label, page.Rows[0].Text, page.Rows[0].Note));
        Assert.EndsWith("K/D 2.00", page.Text, StringComparison.Ordinal);
        Assert.All(page.Rows, r => Assert.InRange(r.Note!.Length, 1, ContentRules.MaxRowText));
        Assert.All(page.Actions!, a => Assert.InRange(a.Label.Length, 1, ContentRules.MaxLabel));
        Assert.Equal(("Mirage · 13 : 9", page.Rows[0].Id), (detail!.Title, detail.OfRow));
        Assert.Contains("Duration: 1 min", detail.LongText, StringComparison.Ordinal);
        history.Action(page.Rows[3].Peek!);
        Assert.Equal("Mirage · 13 : 6", View(history).Detail!.Title);
    }

    [Fact]
    public void Matches_are_kept_in_a_file_the_newest_fifty()
    {
        var history = History();
        for (int i = 0; i < 53; i++)
            Play(history, 13, 5, kills: i);
        var kept = History().Matches;
        Assert.Equal((MatchStore.Max, 52, 3), (kept.Count, kept[0].Kills, kept[^1].Kills));
        Assert.Equal(history.Matches, kept);
        Assert.Equal([MatchStore.FileName], Directory.GetFiles(Data).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[null,{},{\"Map\":5}]")]
    [InlineData("[null,{\"Result\":\"Win\"}]")]
    public void A_broken_file_starts_empty_and_is_replaced(string content)
    {
        Directory.CreateDirectory(Data);
        File.WriteAllText(Path.Combine(Data, MatchStore.FileName), content);
        var history = History();
        Assert.Empty(history.Matches);
        Play(history, 13, 5);
        Assert.Single(History().Matches);
    }

    [Fact]
    public void Clearing_asks_once_more_for_five_seconds()
    {
        UseEnglish();
        var history = History();
        Play(history, 13, 5);
        Assert.Equal("Clear history", View(history).Page!.Actions![0].Label);
        history.Action(HistoryView.ClearAction);
        Assert.Equal("Press again to delete", View(history).Page!.Actions![0].Label);
        _time.Pass(5);
        Assert.False(history.Confirming);
        Assert.Equal("Clear history", View(history).Page!.Actions![0].Label);
        history.Action(HistoryView.ClearAction);
        Assert.Single(history.Matches);
        _time.Pass(4);
        history.Action(HistoryView.ClearAction);
        Assert.Empty(history.Matches);
        Assert.Empty(History().Matches);
        Assert.Equal((null, null), View(history));
    }

    [Fact]
    public void History_switches_are_followed()
    {
        UseEnglish();
        var history = History();
        _off.Add("history-notice");
        Play(history, 13, 1, kills: 1);
        Assert.Null(Play(history, 13, 2, kills: 2));
        _off.Add("history-streak");
        Assert.DoesNotContain("in a row", View(history).Page!.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("in a row", View(history).Detail!.LongText, StringComparison.Ordinal);
        _off.Add("history");
        Assert.Equal((null, null), View(history));
        Play(history, 13, 3, kills: 3);
        Assert.Equal(2, History().Matches.Count);
    }

    [Fact]
    public async Task The_plugin_publishes_the_history_and_clears_it()
    {
        var (steam, _) = FakeSteam();
        var island = new Island();
        string data = Path.Combine(_root, "data");
        await using var service = new Cs2Service(data, () => steam, 0, _time);
        using var stop = new CancellationTokenSource();
        var run = service.StartAsync(island, stop.Token);
        await island.Until(c => c.Actions is { Count: > 0 });
        string token = TokenStore.LoadOrCreate(data);
        await Send(service.Port, Post(Json(token: token, ct: 0, t: 0)));
        await Send(service.Port, Post(Json(token: token, mapPhase: "gameover", ct: 13)));
        await island.Until(_ => island.Find(HistoryView.PageId) is not null && island.Find(HistoryView.DetailId) is not null);
        await service.OnActionAsync(HistoryView.PageId, HistoryView.ClearAction, stop.Token);
        await island.Until(_ => island.Find(HistoryView.PageId)?.Actions is [{ Selected: true }]);
        await service.OnActionAsync(HistoryView.PageId, HistoryView.ClearAction, stop.Token);
        await island.Until(_ => island.Find(HistoryView.PageId) is null && island.Find(HistoryView.DetailId) is null);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public void Settings_are_complete_and_grouped()
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "../../../../../src/Plugins/Masthead.Cs2/plugin.json"));
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var groups = doc.RootElement.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("id").GetString()).ToHashSet();
        var settings = doc.RootElement.GetProperty("settings").EnumerateArray().ToArray();
        Assert.All(settings, s =>
        {
            Assert.Contains(s.GetProperty("group").GetString(), groups);
            Assert.False(string.IsNullOrWhiteSpace(s.GetProperty("names").GetProperty("tr").GetString()));
            Assert.True(Masthead.Core.Plugins.PluginManifest.IsId(s.GetProperty("id").GetString()!));
        });
        // Koddaki her ayar bildirilmiş, bildirilen her ayar kodda kullanılıyor olmalı.
        var declared = settings.Select(s => s.GetProperty("id").GetString()!).Order(StringComparer.Ordinal);
        Assert.Equal(Cs2View.Settings.Order(StringComparer.Ordinal), declared);
    }
}
