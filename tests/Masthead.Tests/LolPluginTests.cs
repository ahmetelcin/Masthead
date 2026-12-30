using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Masthead.Lol;

namespace Masthead.Tests;

[Collection("language")]
public sealed class LolPluginTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ada-lol").FullName;
    private static readonly DateTimeOffset Today = new(2026, 12, 30, 21, 15, 0, TimeSpan.FromHours(3));

    public void Dispose()
    {
        LanguageTests.UseTurkish();
        Directory.Delete(_root, recursive: true);
    }

    private static void UseEnglish() => Language.Use("en", CultureInfo.InvariantCulture, CultureInfo.InvariantCulture);

    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    private static object Player(string name, string team, string champion, int kills = 0, int deaths = 0, int assists = 0, int cs = 0,
        bool dead = false, double respawn = 0) => new
        {
            championName = champion,
            isBot = false,
            isDead = dead,
            level = 9,
            respawnTimer = respawn,
            riotId = $"{name}#TR1",
            riotIdGameName = name,
            summonerName = $"{name}#TR1",
            team,
            scores = new { kills, deaths, assists, creepScore = cs, wardScore = 12.4 },
        };

    /// <summary>Riot'un örnek yanıtının biçiminde, kısaltılmış; adlar uydurma.</summary>
    private static string Json(string mode = "CLASSIC", int map = 11, double time = 600, int kills = 3, int deaths = 1, int assists = 5,
        int cs = 84, bool dead = false, double respawn = 0, string champion = "Annie", string me = "Me", params object[] events) =>
        JsonSerializer.Serialize(new
        {
            activePlayer = new
            {
                riotId = $"{me}#TR1",
                summonerName = $"{me}#TR1",
                currentGold = 1250.7,
                level = 9,
                championStats = new { currentHealth = 640.2, maxHealth = 1200.0 },
            },
            allPlayers = new[]
            {
                Player(me, "ORDER", champion, kills, deaths, assists, cs, dead, respawn),
                Player("Friend", "ORDER", "Garen", kills: 4),
                Player("Foe", "CHAOS", "Darius", kills: 2),
            },
            events = new { Events = events },
            gameData = new { gameMode = mode, gameTime = time, mapName = $"Map{map}", mapNumber = map, mapTerrain = "Default" },
        });

    private static object Event(int id, string name, double time = 599, string? killer = null, string? victim = null, string[]? assisters = null,
        int streak = 0, string? turret = null, string? inhibitor = null, string? recipient = null, string? result = null) => new
        {
            EventID = id,
            EventName = name,
            EventTime = time,
            KillerName = killer,
            VictimName = victim,
            Assisters = assisters,
            KillStreak = streak,
            TurretKilled = turret,
            InhibKilled = inhibitor,
            Recipient = recipient,
            Result = result,
        };

    private static LolData Read(string json) => Assert.IsType<LolData>(LolParser.Parse(json));

    private static LolSnapshot Shown(string json)
    {
        var tracker = new LolTracker(() => Today);
        tracker.Next(Read(json), At(0));
        return tracker.Snapshot(At(0))!;
    }

    private static string Text(IReadOnlyList<IslandRow> rows, string id) => rows.Single(r => r.Id == id).Text;

    [Fact]
    public void Parser_reads_the_shape_of_Riots_sample()
    {
        var data = Read("""
            {"activePlayer":{"abilities":{},"championStats":{"currentHealth":0.0,"maxHealth":0.0},"currentGold":0.0,"level":1,"summonerName":"Riot Tuxedo"},
             "allPlayers":[{"championName":"Annie","isBot":false,"isDead":false,"items":[],"level":1,"position":"","respawnTimer":0.0,
               "scores":{"assists":0,"creepScore":0,"deaths":0,"kills":0,"wardScore":0.0},"skinID":0,"summonerName":"Riot Tuxedo","team":"ORDER"}],
             "events":{"Events":[{"EventID":0,"EventName":"GameStart","EventTime":0.0}]},
             "gameData":{"gameMode":"CLASSIC","gameTime":0.000000000,"mapName":"Map11","mapNumber":11,"mapTerrain":"Default"}}
            """);
        Assert.Equal(("CLASSIC", 11, 0.0), (data.Mode, data.Map, data.Time));
        Assert.Equal("Annie", Assert.Single(data.Players).Champion);
        Assert.Equal("GameStart", Assert.Single(data.Events).Name);
        var tracker = new LolTracker(() => Today);
        tracker.Next(data, At(0));
        Assert.Equal("Annie", tracker.Snapshot(At(0))!.Me!.Champion);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1]")]
    [InlineData("{}")]
    [InlineData("""{"errorCode":"RPC_ERROR","httpStatus":404}""")]
    [InlineData("""{"gameData":{"gameTime":"x"}}""")]
    public void Parser_refuses_what_is_not_a_match(string? json) => Assert.Null(LolParser.Parse(json));

    [Fact]
    public void Missing_and_mistyped_fields_never_throw()
    {
        var data = Read("""
            {"gameData":{"gameTime":5,"gameMode":7},"activePlayer":{"error":"Spectator mode doesn't currently support this feature"},
             "allPlayers":[5,{},{"scores":"x","level":"9","isDead":"yes","respawnTimer":null,"championName":[]}],
             "events":{"Events":[3,{"EventID":"a"},{"EventID":1,"EventName":"ChampionKill","Assisters":[1,null],"KillStreak":1e99}]}}
            """);
        Assert.Null(data.Self);
        Assert.Equal(2, data.Players.Count);
        Assert.Empty(Assert.Single(data.Events).Assisters);
        var view = Shown("""{"gameData":{"gameTime":5},"allPlayers":{},"events":[],"activePlayer":{"riotId":"a#b"}}""");
        Assert.Null(view.Me);
        Assert.Empty(LolView.Rows(view, _ => true));
    }

    [Fact]
    public void The_normal_game_shows_score_player_and_objectives()
    {
        UseEnglish();
        var view = Shown(Json(events:
        [
            Event(0, "GameStart", 0),
            Event(1, "DragonKill", killer: "Me"),
            Event(2, "DragonKill", killer: "Foe"),
            Event(3, "BaronKill", killer: "Friend"),
            Event(4, "HeraldKill", killer: "Foe"),
            Event(5, "TurretKilled", turret: "Turret_T2_L_03_A", killer: "Minion_T100L0S1N1"),
            Event(6, "TurretKilled", turret: "Turret_TOrder_L1_P3_42", killer: "Foe"),
            Event(7, "TurretKilled", turret: "Turret_T2_R_03_A", killer: "Me"),
        ]));
        var page = LolView.Match(view, _ => true);
        Assert.True(page.PanelOnly);
        Assert.Equal(("main", "Summoner's Rift", "10:00"), (page.Id, page.Title, page.Text));
        var rows = page.Rows!;
        Assert.InRange(rows.Count, 1, ContentRules.MaxRows);
        Assert.All(rows, r => Assert.InRange(r.Label.Length, 1, ContentRules.MaxLabel));
        Assert.All(rows, r => Assert.InRange(r.Text.Length, 1, ContentRules.MaxRowText));
        Assert.Equal("7 : 2", Text(rows, "score"));
        Assert.Equal("3 / 1 / 5", Text(rows, "kda"));
        Assert.Equal("KDA 8.00", rows.Single(r => r.Id == "kda").Note);
        Assert.Equal("84 · 8.4/min", Text(rows, "cs"));
        Assert.Equal("1250 gold · level 9", Text(rows, "gold"));
        Assert.Equal("641 / 1200", Text(rows, "health"));
        Assert.Equal("12", Text(rows, "ward"));
        Assert.Equal("Drake 1-1 · Baron 1-0 · Herald 0-1", Text(rows, "objectives"));
        Assert.Equal("2 : 1", Text(rows, "towers"));
        // Başkalarının adı hiçbir yerde görünmez.
        string shown = JsonSerializer.Serialize(page);
        Assert.DoesNotContain("Friend", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("Foe", shown, StringComparison.Ordinal);
    }

    [Fact]
    public void Aram_arena_and_tft_leave_out_what_they_do_not_have()
    {
        UseEnglish();
        string[] Ids(string mode, int map) => [.. LolView.Rows(Shown(Json(mode, map)), _ => true).Select(r => r.Id)];
        Assert.Equal(["score", "kda", "cs", "gold", "health", "towers"], Ids("ARAM", 12));
        Assert.Equal(["kda", "gold", "health"], Ids("CHERRY", 30));
        Assert.Equal(["gold"], Ids("TFT", 22));
        Assert.Equal("level 9", Text(LolView.Rows(Shown(Json("TFT", 22)), _ => true), "gold"));
        Assert.Equal("League of Legends", LolView.Match(Shown(Json("NEWMODE", 99)), _ => true).Title);
    }

    [Fact]
    public void A_dead_player_sees_the_respawn_time()
    {
        UseEnglish();
        var view = Shown(Json(dead: true, respawn: 22.3));
        Assert.Equal("Back in 23 s", Text(LolView.Rows(view, _ => true), "health"));
        Assert.Equal("Dead", Text(LolView.Rows(view, s => s != "respawn"), "health"));
        Assert.Equal("Back in 23 s", Text(LolView.Rows(view, s => s != "health"), "health"));
    }

    [Fact]
    public void Each_switch_hides_its_line()
    {
        UseEnglish();
        var view = Shown(Json());
        foreach (string id in new[] { "score", "kda", "health", "ward", "towers" })
            Assert.DoesNotContain(LolView.Rows(view, s => s != id), r => r.Id == id);
        Assert.Equal("8.4/min", Text(LolView.Rows(view, s => s != "cs"), "cs"));
        Assert.Equal("84", Text(LolView.Rows(view, s => s != "cs-per-min"), "cs"));
        Assert.Equal("level 9", Text(LolView.Rows(view, s => s != "gold"), "gold"));
        Assert.Equal("1250 gold", Text(LolView.Rows(view, s => s != "level"), "gold"));
        foreach (string id in new[] { "dragons", "barons", "heralds" })
            Assert.Equal(2, Text(LolView.Rows(view, s => s != id), "objectives").Split('·').Length);
        Assert.Null(LolView.Match(view, s => s != "time").Text);
        Assert.Equal("League of Legends", LolView.Match(view, s => s != "mode").Title);
        Assert.Equal("LoL", LolView.Overlay(view, s => s != "time").Title);
        Assert.False(LolView.Overlay(view, s => s != "overlay-in-game").OnlyInGame);
        Assert.Empty(LolView.Rows(view, _ => false));
    }

    [Fact]
    public void Events_before_the_first_sight_and_repeated_events_are_quiet()
    {
        var tracker = new LolTracker(() => Today);
        object old = Event(1, "ChampionKill", killer: "Me", victim: "Foe");
        Assert.Empty(tracker.Next(Read(Json(events: [old])), At(0)).Notices);
        object fresh = Event(2, "ChampionKill", time: 601, killer: "Foe", victim: "Me");
        Assert.Equal(LolEventKind.Death, Assert.Single(tracker.Next(Read(Json(time: 601, events: [old, fresh])), At(1)).Notices).Kind);
        Assert.Empty(tracker.Next(Read(Json(time: 602, events: [old, fresh])), At(2)).Notices);
        // Uzun kopukluktan sonra gelen eski olaylar da sessizdir.
        Assert.Empty(tracker.Next(Read(Json(time: 700, events: [old, fresh, Event(3, "DragonKill", time: 640, killer: "Me")])), At(100)).Notices);
    }

    [Fact]
    public void Own_events_and_objectives_are_told_apart()
    {
        var tracker = new LolTracker(() => Today);
        tracker.Next(Read(Json()), At(0));
        var notices = tracker.Next(Read(Json(time: 601, events:
        [
            Event(1, "ChampionKill", killer: "Me", victim: "Foe"),
            Event(2, "Multikill", killer: "Me", streak: 3),
            Event(3, "Multikill", killer: "Friend", streak: 5),
            Event(4, "ChampionKill", killer: "Friend", victim: "Foe", assisters: ["Me"]),
            Event(5, "ChampionKill", killer: "Friend", victim: "Foe"),
            Event(6, "FirstBlood", recipient: "Me"),
            Event(7, "DragonKill", killer: "Foe"),
            Event(8, "BaronKill", killer: "Me"),
            Event(9, "TurretKilled", turret: "Turret_T1_C_05_A"),
            Event(10, "InhibKilled", inhibitor: "Barracks_T2_R1"),
        ])), At(1)).Notices;
        Assert.Equal(
        [
            new(LolEventKind.Kill), new(LolEventKind.MultiKill, 3), new(LolEventKind.Assist), new(LolEventKind.FirstBlood),
            new(LolEventKind.Dragon, Ours: false), new(LolEventKind.Baron, Ours: true), new(LolEventKind.Tower, Ours: false),
            new(LolEventKind.Inhibitor, Ours: true),
        ], notices);
    }

    [Fact]
    public void Notices_follow_their_switches()
    {
        UseEnglish();
        LolNotice[] events = [new(LolEventKind.Kill), new(LolEventKind.MultiKill, 3)];
        Assert.Equal("Triple kill", Assert.Single(LolView.Notices(events, _ => true)).Title);
        Assert.Equal("Kill", Assert.Single(LolView.Notices(events, s => s != "notice-multikill")).Title);
        Assert.Equal("Double kill", Assert.Single(LolView.Notices([new(LolEventKind.MultiKill, 2)], s => s == "notice-double")).Title);
        Assert.Empty(LolView.Notices([new(LolEventKind.MultiKill, 2)], s => s == "notice-multikill"));
        Assert.All(Enum.GetValues<LolEventKind>(), k => Assert.Single(LolView.Notices([new(k, 3, true)], _ => true)));
        Assert.All(Enum.GetValues<LolEventKind>(), k => Assert.Empty(LolView.Notices([new(k, 3, true)], _ => false)));
    }

    [Fact]
    public void A_match_is_finished_once_with_its_result()
    {
        var tracker = new LolTracker(() => Today);
        Assert.Null(tracker.Next(Read(Json()), At(0)).Finished);
        var end = Json(time: 1880, events: [Event(9, "GameEnd", time: 1880, result: "Win")]);
        var step = tracker.Next(Read(end), At(1));
        Assert.Equal(new LolMatch("Annie", "CLASSIC", LolResult.Win, 3, 1, 5, 84, 1880, Today), step.Finished);
        Assert.Equal(LolEventKind.MatchWon, Assert.Single(step.Notices).Kind);
        Assert.Null(tracker.Next(Read(end), At(2)).Finished);
        Assert.Null(tracker.Lost(At(600)));
    }

    [Fact]
    public void A_match_without_a_result_is_saved_as_unknown_after_a_long_silence()
    {
        var tracker = new LolTracker(() => Today);
        tracker.Next(Read(Json()), At(0));
        Assert.Null(tracker.Lost(At(30)));
        Assert.Null(tracker.Snapshot(At(30)));
        // Yeniden bağlanma aynı maçtır.
        Assert.Null(tracker.Next(Read(Json(time: 660)), At(60)).Finished);
        Assert.Equal(LolResult.Unknown, tracker.Lost(At(300))!.Result);

        tracker.Next(Read(Json()), At(400));
        var next = tracker.Next(Read(Json(time: 5, champion: "Jinx")), At(420));
        Assert.Equal("Annie", next.Finished!.Champion);
    }

    [Fact]
    public void A_champion_name_that_changes_is_still_the_same_match()
    {
        var tracker = new LolTracker(() => Today);
        tracker.Next(Read(Json(champion: "Viego")), At(0));
        Assert.Null(tracker.Next(Read(Json(time: 601, champion: "Darius")), At(1)).Finished);
        Assert.Equal("Viego", tracker.Lost(At(600))!.Champion);
    }

    [Theory]
    [InlineData("PRACTICETOOL")]
    [InlineData("TUTORIAL_MODULE_1")]
    [InlineData("TFT")]
    public void Practice_and_tft_are_not_kept(string mode)
    {
        var tracker = new LolTracker(() => Today);
        tracker.Next(Read(Json(mode)), At(0));
        Assert.Null(tracker.Lost(At(600)));
    }

    private static LolMatch Match(LolResult result, int kills = 1) => new("Annie", "ARAM", result, kills, 2, 3, 40, 1200, Today);

    [Fact]
    public void History_keeps_the_last_twenty_and_survives_a_broken_file()
    {
        var history = new LolHistory(_root);
        Assert.Empty(history.Matches);
        for (int i = 0; i < 25; i++)
            Assert.True(history.Add(Match(LolResult.Win, i)));
        var read = new LolHistory(_root).Matches;
        Assert.Equal(20, read.Count);
        Assert.Equal((24, 5), (read[0].Kills, read[^1].Kills));
        Assert.Equal(Today, read[0].Date);
        Assert.Equal(["matches.json"], Directory.GetFiles(_root).Select(Path.GetFileName));

        foreach (string broken in new[] { "{ not json", "{}", "[null,{}]", "[{\"Result\":\"Maybe\"}]" })
        {
            File.WriteAllText(Path.Combine(_root, "matches.json"), broken);
            Assert.Empty(new LolHistory(_root).Matches);
        }
        Assert.True(new LolHistory(_root).Add(Match(LolResult.Loss)));
        Assert.Single(new LolHistory(_root).Matches);
    }

    [Fact]
    public void The_streak_skips_unknown_results()
    {
        LolMatch[] matches = [Match(LolResult.Unknown), Match(LolResult.Win), Match(LolResult.Unknown), Match(LolResult.Win), Match(LolResult.Loss)];
        Assert.Equal((LolResult.Win, 2), LolHistory.Streak(matches));
        Assert.Equal((2, 1), LolHistory.Totals(matches));
        Assert.Equal((LolResult.Unknown, 0), LolHistory.Streak([Match(LolResult.Unknown)]));
    }

    [Fact]
    public void The_history_page_lists_the_latest_eight()
    {
        UseEnglish();
        Assert.Null(LolView.History([]));
        var page = LolView.History([.. Enumerable.Range(0, 10).Select(i => Match(i < 3 ? LolResult.Loss : LolResult.Win))])!;
        Assert.Equal(("history", "Match history", true), (page.Id, page.Title, page.PanelOnly));
        Assert.Equal("7 won · 3 lost · 3 losses in a row", page.Text);
        Assert.Equal(8, page.Rows!.Count);
        Assert.Equal(("Annie", "Loss · 1/2/3 · 40 CS · 20:00", "30 Dec · ARAM"), (page.Rows[0].Label, page.Rows[0].Text, page.Rows[0].Note));
        var longest = LolView.History([new LolMatch("Nunu & Willump", "CLASSIC", LolResult.Unknown, 20, 20, 40, 400, 3900, Today)])!;
        Assert.InRange(longest.Rows![0].Text.Length, 1, ContentRules.MaxRowText);
    }

    private sealed class Island : IIslandContext
    {
        public Dictionary<string, IslandContent> Contents { get; } = [];

        public List<IslandContent> Notices { get; } = [];

        public HashSet<string> Off { get; } = ["waiting", "overlay", "notice-kill"];

        public IslandOverlay? Overlay { get; private set; }

        public int Shows, Hides, Publishes;

        public bool IsOn(string setting) => !Off.Contains(setting);

        public void ShowOverlay(IslandOverlay overlay) => (Overlay, Shows) = (overlay, Shows + 1);

        public void HideOverlay(string id) => (Overlay, Hides) = (null, Hides + 1);

        public void Publish(IslandContent content) => (Contents[content.Id], Publishes) = (content, Publishes + 1);

        public void Remove(string contentId) => Contents.Remove(contentId);

        public void Notify(IslandContent content, TimeSpan? duration = null, bool transient = false, bool dropWhenHidden = false) => Notices.Add(content);

        public void Log(string message, Exception? error = null) { }
    }

    [Fact]
    public async Task The_service_follows_a_match_from_start_to_history()
    {
        var island = new Island();
        string? answer = null;
        var at = TimeSpan.Zero;
        await using var service = new LolService(_ => Task.FromResult<string?>(answer), _root, () => at, () => Today);
        async Task<double> Poll(string? json)
        {
            answer = json;
            at += At(1);
            return (await service.Poll(island, CancellationToken.None)).TotalSeconds;
        }

        Assert.Equal(5, await Poll(null));
        Assert.Empty(island.Contents);
        Assert.Equal((0, 0), (island.Shows, island.Hides));

        Assert.Equal(1, await Poll(Json()));
        Assert.Equal(["main"], island.Contents.Keys);
        Assert.Null(island.Overlay);
        island.Off.Remove("overlay");
        await Poll(Json());
        await Poll(Json());
        Assert.Equal((1, 0, 1), (island.Shows, island.Hides, island.Publishes));
        Assert.True(island.Overlay is { Id: "match", OnlyInGame: true });

        await Poll(Json(time: 900, events: [Event(1, "GameEnd", time: 900, result: "Lose")]));
        Assert.Equal("lol-notice-match", Assert.Single(island.Notices).Id);
        Assert.Contains("history", island.Contents.Keys);
        Assert.Single(new LolHistory(_root).Matches);

        at += At(20);
        Assert.Equal(5, await Poll(null));
        Assert.Equal(["history"], island.Contents.Keys);
        Assert.Equal((null, 1), (island.Overlay, island.Hides));

        island.Off.Add("history");
        island.Off.Remove("waiting");
        await Poll(null);
        Assert.Equal(["main"], island.Contents.Keys);
        Assert.Null(island.Contents["main"].Rows);
    }

    [Fact]
    public async Task With_history_off_nothing_is_written_and_closing_saves_a_quiet_match()
    {
        var island = new Island();
        string? answer = Json();
        var at = TimeSpan.Zero;
        var off = new LolService(_ => Task.FromResult<string?>(answer), _root, () => at, () => Today);
        island.Off.Add("history");
        await off.Poll(island, CancellationToken.None);
        at = At(60);
        await off.DisposeAsync();
        Assert.Empty(Directory.GetFiles(_root));

        island.Off.Remove("history");
        at = TimeSpan.Zero;
        var on = new LolService(_ => Task.FromResult<string?>(answer), _root, () => at, () => Today);
        await on.Poll(island, CancellationToken.None);
        at = At(60);
        await on.DisposeAsync();
        Assert.Equal(LolResult.Unknown, Assert.Single(new LolHistory(_root).Matches).Result);
    }

    /// <summary>Oyunun yerine, kendi imzaladığı sertifikayla yanıt veren yerel sunucu.</summary>
    private static async Task<string?> Ask(int status, string body)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var signed = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        // Windows geçici anahtarla sunucu açamaz.
        using var certificate = X509CertificateLoader.LoadPkcs12(signed.Export(X509ContentType.Pkcs12), null);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var served = Task.Run(async () =>
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync();
                await using var tls = new SslStream(client.GetStream());
                await tls.AuthenticateAsServerAsync(certificate);
                await tls.ReadAtLeastAsync(new byte[2048], 1);
                await tls.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} X\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"));
                await tls.FlushAsync();
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                // İstemci büyük yanıtı yarıda keser.
            }
        });
        using var game = new LiveClient(((IPEndPoint)listener.LocalEndpoint).Port);
        string? answer = await game.ReadAsync(CancellationToken.None);
        await served;
        return answer;
    }

    [Fact]
    public async Task The_client_reads_a_self_signed_local_server_within_limits()
    {
        Assert.Equal("{}", await Ask(200, "{}"));
        Assert.Null(await Ask(404, "{}"));
        Assert.Null(await Ask(200, new string('a', 3 * 1024 * 1024)));
    }

    [Fact]
    public void Settings_are_complete_grouped_and_short()
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "../../../../../src/Plugins/Masthead.Lol/plugin.json"));
        using var doc = JsonDocument.Parse(json);
        var groups = doc.RootElement.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("id").GetString()).ToHashSet();
        var settings = doc.RootElement.GetProperty("settings").EnumerateArray().ToArray();
        Assert.InRange(settings.Length, 1, 40);
        Assert.All(settings, s =>
        {
            Assert.Contains(s.GetProperty("group").GetString(), groups);
            Assert.InRange(s.GetProperty("name").GetString()!.Length, 1, 60);
            Assert.InRange(s.GetProperty("names").GetProperty("tr").GetString()!.Length, 1, 60);
            if (s.TryGetProperty("note", out var note))
            {
                Assert.InRange(note.GetString()!.Length, 1, 200);
                Assert.InRange(s.GetProperty("notes").GetProperty("tr").GetString()!.Length, 1, 200);
            }
        });
        var declared = settings.Select(s => s.GetProperty("id").GetString()!).Order(StringComparer.Ordinal);
        Assert.Equal(LolView.Settings.Order(StringComparer.Ordinal), declared);
    }

    /// <summary>Maç yokken beş saniyede bir bakılır; değişen ayar bunu beklemez.</summary>
    [Fact]
    public async Task Changed_setting_is_shown_at_once()
    {
        int polls = 0;
        await using var service = new LolService(_ => { Interlocked.Increment(ref polls); return Task.FromResult<string?>(null); }, Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        using var stop = new CancellationTokenSource();
        var run = service.StartAsync(new Island(), stop.Token);
        while (Volatile.Read(ref polls) == 0)
            await Task.Delay(5);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        service.ChangeSettings();
        while (Volatile.Read(ref polls) < 2 && watch.Elapsed < TimeSpan.FromSeconds(4))
            await Task.Delay(5);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2));
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }
}
