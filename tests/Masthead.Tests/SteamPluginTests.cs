using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Masthead.Core.Content;
using Masthead.Steam;

namespace Masthead.Tests;

public sealed class SteamPluginTests
{
    private const long MB = 1L << 20;

    private static DateTime At(string time) => DateTime.ParseExact("2026-12-29 " + time, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Line(string time, string text) => $"[2026-12-29 {time}] {text}\r";

    private static string Started(string time, long done, long total, int app = 730) =>
        Line(time, $"AppID {app} update started : download {done}/{total}, store 0/0, reuse 0/0, delta 0/0, stage 0/5 ");

    private static string State(string time, string state, int app = 730) => Line(time, $"AppID {app} state changed : {state}");

    private static string Rate(string time, string mbps) => Line(time, $"Current download rate: {mbps} Mbps");

    private static string Done(string time, int app = 730) => Line(time, $"AppID {app} finished update, 1 mounted depots (BuildID 1) : 2 (3),");

    private static SteamActivity Read(params string[] lines)
    {
        var activity = new SteamActivity();
        foreach (string line in lines)
            activity.Read(line);
        return activity;
    }

    private const string Running = "Fully Installed,Update Queued,Update Running,";
    private const long Total = 1_000_000_000;

    [Fact]
    public void Rates_add_up_over_time_even_with_a_Turkish_region()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        try
        {
            var run = Read(Started("19:00:00", 0, Total), State("19:00:00", Running), Rate("19:01:00", "31.036")).Run(730)!;
            var state = run.Estimate(At("19:01:00"));
            // 31,036 Mbit/sn, 60 sn.
            Assert.Equal(232_770_000, state.Done);
            Assert.True(state.Estimated);
            Assert.Equal(31.036, state.Mbps);
            Assert.InRange(state.Left!.Value.TotalSeconds, 197, 199);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Nothing_is_guessed_before_the_first_rate()
    {
        var state = Read(Started("19:00:00", 0, Total)).Run(730)!.Estimate(At("19:00:30"));
        Assert.Equal((null, 0d, null), (state.Done, state.Mbps, state.Left));
    }

    [Fact]
    public void Estimate_stops_at_99_percent_and_does_not_run_on_without_news()
    {
        var run = Read(Started("19:00:00", 0, Total), Rate("19:01:00", "8.000")).Run(730)!;
        Assert.Equal(150_000_000, run.Estimate(At("19:02:30")).Done);
        var late = run.Estimate(At("20:00:00"));
        Assert.Equal((150_000_000L, 0d, null), (late.Done, late.Mbps, late.Left));

        var fast = Read(Started("19:00:00", 0, Total), Rate("19:01:00", "800.000")).Run(730)!.Estimate(At("19:01:00"));
        Assert.Equal((990_000_000L, null), (fast.Done, fast.Left));
    }

    [Fact]
    public void Zero_rate_gives_no_time_left()
    {
        var state = Read(Started("19:00:00", 0, Total), Rate("19:01:00", "8.000"), Rate("19:02:00", "0.000")).Run(730)!.Estimate(At("19:02:10"));
        Assert.Equal((60_000_000L, 0d, null), (state.Done, state.Mbps, state.Left));
    }

    [Fact]
    public void A_clock_set_back_adds_nothing_and_breaks_nothing()
    {
        var run = Read(Started("19:00:00", 0, Total), Rate("19:01:00", "8.000"), Rate("18:01:00", "8.000")).Run(730)!;
        Assert.Equal(60_000_000, run.Estimate(At("17:00:00")).Done);
        var activity = Read(Started("19:00:00", 0, Total), Rate("18:00:00", "8.000"), Rate("18:01:00", "8.000"));
        Assert.Equal(60_000_000, activity.Run(730)!.Estimate(At("18:01:00")).Done);
    }

    [Fact]
    public void A_real_value_from_the_manifest_takes_over()
    {
        var run = Read(Started("19:00:00", 0, Total), Rate("19:01:00", "8.000")).Run(730)!;
        run.Observe(0, At("19:01:00"));
        Assert.Equal(60_000_000, run.Estimate(At("19:01:00")).Done);
        // Değer değişti: artık oradan sayılır, tahmin daha yüksek olsa bile.
        run.Observe(40_000_000, At("19:01:00"));
        var state = run.Estimate(At("19:01:00"));
        Assert.Equal((40_000_000L, false), (state.Done, state.Estimated));
        Assert.Equal(50_000_000, run.Estimate(At("19:01:10")).Done);
    }

    [Fact]
    public void Estimate_does_not_move_backwards()
    {
        var activity = Read(Started("19:00:00", 0, Total), Rate("19:01:00", "80.000"));
        var run = activity.Run(730)!;
        Assert.Equal(900_000_000, run.Estimate(At("19:01:30")).Done);
        activity.Read(Rate("19:02:00", "0.000"));
        Assert.Equal(900_000_000, run.Estimate(At("19:02:00")).Done);
    }

    [Fact]
    public void Pause_and_resume_count_from_the_resumed_value()
    {
        var activity = Read(Started("19:00:00", 0, Total), State("19:00:00", Running), Rate("19:01:00", "8.000"));
        activity.Read(State("19:01:10", "Update Required,Fully Installed,Update Paused,"));
        Assert.Null(activity.Run(730));
        Assert.Empty(activity.Active);
        activity.Read(Rate("19:02:00", "50.000"));
        activity.Read(State("21:00:00", Running));
        activity.Read(Started("21:00:00", 70_000_000, Total));
        activity.Read(Rate("21:01:00", "8.000"));
        Assert.Equal(130_000_000, activity.Run(730)!.Estimate(At("21:01:00")).Done);
    }

    [Fact]
    public void The_rate_belongs_to_the_download_started_last()
    {
        var activity = Read(Started("19:00:00", 0, Total, 1), Started("19:00:30", 0, Total, 2), Rate("19:01:30", "8.000"));
        Assert.Null(activity.Run(1)!.Estimate(At("19:01:30")).Done);
        Assert.Equal(60_000_000, activity.Run(2)!.Estimate(At("19:01:30")).Done);
    }

    [Fact]
    public void Finishes_are_reported_once_with_their_size()
    {
        var activity = Read(Started("19:00:00", 0, Total), Done("19:05:00"), Done("19:05:00"), Done("19:06:00", 9),
            Started("19:07:00", 0, 5 * MB, 7), Done("19:07:30", 7));
        var finished = activity.TakeFinished();
        Assert.Equal([new(730, Total), new(9, null), new SteamFinish(7, 5 * MB)], finished);
        Assert.Equal([false, false, true], finished.Select(f => f.IsSmall));
        Assert.Empty(activity.TakeFinished());
    }

    [Fact]
    public void Running_time_comes_from_the_log_and_ends_with_the_game_or_Steam()
    {
        var activity = Read(State("19:00:00", "Fully Installed,App Running,"), State("19:30:00", "Fully Installed,Update Queued,App Running,"));
        Assert.Equal(At("19:00:00"), activity.RunningSince(730));
        activity.Read(State("19:40:00", "Fully Installed,"));
        Assert.Null(activity.RunningSince(730));
        activity.Read(State("19:41:00", "Fully Installed,App Running,"));
        activity.Read(Started("19:41:00", 0, Total, 5));
        activity.Read(Line("20:00:00", "Client version: 1"));
        Assert.Null(activity.RunningSince(730));
        Assert.Null(activity.Run(5));
        Assert.Empty(activity.Active);
    }

    [Fact]
    public void Log_tail_skips_old_finishes_and_survives_renewal()
    {
        string folder = Directory.CreateTempSubdirectory("steamlog").FullName;
        try
        {
            string current = Path.Combine(folder, "content_log.txt"), previous = Path.Combine(folder, "content_log.previous.txt");
            void Write(string path, params string[] lines) => File.AppendAllText(path, string.Concat(lines.Select(l => l + "\n")));
            var tail = new SteamLogTail(folder);
            var activity = new SteamActivity();
            Assert.Empty(tail.Read(activity));
            Write(previous, Started("18:00:00", 0, Total), State("18:00:00", Running), Done("18:10:00", 1));
            Write(current, Done("18:20:00", 2), Rate("18:00:20", "8.000"));
            // Eski bitişler bildirilmez; süren indirme önceki günlükten de anlaşılır.
            Assert.Empty(tail.Read(activity));
            Assert.Equal([730], activity.Active.Keys);
            // Yarım satır bekletilir.
            File.AppendAllText(current, Done("19:00:00", 3)[..20]);
            Assert.Empty(tail.Read(activity));
            File.AppendAllText(current, Done("19:00:00", 3)[20..] + "\n");
            Assert.Equal([3], tail.Read(activity).Select(f => f.App));
            // Günlük yenilendi: eskisinin okunmamış sonu da okunur.
            Write(current, Done("19:30:00", 4));
            File.Move(current, previous, overwrite: true);
            Write(current, Done("19:31:00", 5));
            Assert.Equal([4, 5], tail.Read(activity).Select(f => f.App));
            Assert.Equal([730], activity.Active.Keys);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static readonly DownloadOptions All = new(Size: true, Estimate: true, Speed: true, InBytes: true, TimeLeft: true, OpenButton: true);

    private static DownloadView View(int app, long total, DownloadRun? run, long downloaded = 0) =>
        new(app, "Oyun", new SteamManifest("Oyun", total, downloaded, 0, 0), new SteamStart(0, total), run);

    [Fact]
    public void An_almost_stopped_download_has_no_time_left()
    {
        var run = Read(Started("19:00:00", 0, 1L << 50), Rate("19:01:00", "0.001")).Run(730)!;
        Assert.DoesNotContain("kaldı", DownloadContent.Build([View(730, 1L << 50, run)], All, At("19:01:00"))!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Estimated_values_are_marked()
    {
        var run = Read(Started("19:00:00", 0, Total), Rate("19:01:00", "8.000")).Run(730)!;
        var content = DownloadContent.Build([View(730, Total, run)], All, At("19:01:00"))!;
        Assert.Equal(("progress", "Oyun", 0.06), (content.Id, content.Title, content.Progress));
        Assert.Equal("~%6 · ~57 / 954 MB · 1,0 MB/s · ~16 dk kaldı", content.Text);
        Assert.Equal("downloads", Assert.Single(content.Actions!).Id);
        Assert.NotNull(ContentRules.Normalize(content));

        var bits = DownloadContent.Build([View(730, Total, run)], All with { InBytes = false, Size = false, TimeLeft = false }, At("19:01:00"))!;
        Assert.Equal("~%6 · 8,0 Mbps", bits.Text);

        var off = DownloadContent.Build([View(730, Total, run)], All with { Estimate = false, Speed = false, TimeLeft = false, OpenButton = false }, At("19:01:00"))!;
        Assert.Equal((null, "954 MB iniyor", null), (off.Progress, off.Text, off.Actions));
    }

    [Fact]
    public void Real_values_are_not_marked_and_unknown_ones_are_not_invented()
    {
        Assert.Null(DownloadContent.Build([], All, At("19:00:00")));
        var real = DownloadContent.Build([View(730, Total, null, downloaded: Total / 2)], All, At("19:00:00"))!;
        Assert.Equal("%50 · 477 / 954 MB", real.Text);
        var unknown = DownloadContent.Build([View(730, Total, null)], All, At("19:00:00"))!;
        Assert.Equal((null, "954 MB iniyor"), (unknown.Progress, unknown.Text));
        var preparing = DownloadContent.Build([new(1, "Oyun", new SteamManifest("Oyun", 0, 0, 100, 10), default, null)], All, At("19:00:00"))!;
        Assert.Equal("%10 · Hazırlanıyor", preparing.Text);
    }

    [Fact]
    public void Several_downloads_become_rows_and_equal_content_is_recognised()
    {
        DownloadView[] views = [View(1, Total, null, downloaded: Total / 2), View(2, Total, null)];
        var content = DownloadContent.Build(views, All, At("19:00:00"))!;
        Assert.Equal(("2 indirme", 0.5), (content.Title, content.Progress));
        Assert.Equal(["%50", ""], content.Rows!.Select(r => r.Text));
        Assert.Equal(["steam-1", "steam-2"], content.Rows!.Select(r => r.Id));
        Assert.True(DownloadContent.Same(content, DownloadContent.Build(views, All, At("19:00:01"))));
        Assert.False(DownloadContent.Same(content, DownloadContent.Build(views, All with { Size = false }, At("19:00:01"))));
        Assert.False(DownloadContent.Same(content, null));
    }

    [Fact]
    public void Game_session_counts_from_the_log_or_from_when_it_was_first_seen()
    {
        var watch = new GameWatch();
        Assert.Equal((null, null, null), watch.Update(0, At("19:00:00"), null));
        var first = watch.Update(730, At("19:10:00"), At("19:00:00"));
        Assert.Equal((730, TimeSpan.FromMinutes(10)), (first.Current!.Value.App, first.Current.Value.Time));
        var ended = watch.Update(0, At("19:30:00"), null);
        Assert.Equal((730, TimeSpan.FromMinutes(30)), ended.Ended);
        Assert.Null(ended.Current);
        // Günlük saati ileride kalmışsa ilk görüldüğü andan sayılır.
        Assert.Equal(TimeSpan.Zero, watch.Update(5, At("19:40:00"), At("23:00:00")).Current!.Value.Time);
        Assert.Equal(TimeSpan.Zero, watch.Update(5, At("18:00:00"), null).Current!.Value.Time);
    }

    [Fact]
    public void A_break_is_suggested_every_two_hours_but_not_for_the_past()
    {
        var watch = new GameWatch();
        Assert.Null(watch.Update(730, At("15:00:00"), At("10:00:00")).Break);
        Assert.Null(watch.Update(730, At("15:59:00"), null).Break);
        Assert.Equal(TimeSpan.FromHours(6), watch.Update(730, At("16:00:00"), null).Break);
        Assert.Null(watch.Update(730, At("16:01:00"), null).Break);
        Assert.Equal(TimeSpan.FromHours(8), watch.Update(730, At("18:00:30"), null).Break);
    }

    [Fact]
    public void Game_and_notices_read_well()
    {
        Assert.Equal(("game", "Oyunda · 1 sa 5 dk", true), GameContent.Page("Oyun", null, TimeSpan.FromMinutes(65)) is var p ? (p.Id, p.Text, p.PanelOnly) : default);
        Assert.Equal("Oyunda", GameContent.Page("Oyun", null, TimeSpan.FromSeconds(30)).Text);
        Assert.Equal("Oyunda", GameContent.Page("Oyun", null, null).Text);
        Assert.Equal(("finished-7", "İndirme bitti · 5 MB"), GameContent.Finished(new(7, 5 * MB), "Oyun", null) is var f ? (f.Id, f.Text) : default);
        Assert.Equal("İndirme bitti", GameContent.Finished(new(7, null), "Oyun", null).Text);
        Assert.Equal("30 dk oynadın", GameContent.Played("Oyun", null, TimeSpan.FromMinutes(30)).Text);
        Assert.Equal("2 sa oldu, bir mola ver", GameContent.Break("Oyun", null, TimeSpan.FromHours(2)).Text);
    }

    private static string Installed(string flags, string name = "Half \\\"Life\\\"", string id = "70") =>
        $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{id}\"\n\t\"name\"\t\t\"{name}\"\n\t\"StateFlags\"\t\t\"{flags}\"\n\t\"LastPlayed\"\t\t\"1767000000\"\n\t\"SizeOnDisk\"\t\t\"1024\"\n\t\"UserConfig\"\n\t{{\n\t}}\n}}";

    [Theory]
    [InlineData("4", false)]
    [InlineData("6", true)]
    [InlineData("518", true)]
    [InlineData("1542", true)]
    public void Installed_games_and_waiting_updates_are_read(string flags, bool update)
    {
        var account = SteamLibrary.Account("""
            "UserLocalConfigStore" { "Broadcast" { "apps" { "70" { "x" "1" } } }
              "Software" { "valve" { "Steam" { "apps" { "70" { "LastPlayed" "1767000100" "Playtime" "600" "Playtime2wks" "30" } } } } } }
            """);
        var game = SteamLibrary.Game(Installed(flags), account)!;
        Assert.Equal(("70", "Half \"Life\"", 1024L, update), (game.Id, game.Name, game.Size, game.NeedsUpdate));
        Assert.Equal(1767000100, game.LastPlayed!.Value.ToUnixTimeSeconds());
        Assert.Equal((TimeSpan.FromHours(10), TimeSpan.FromMinutes(30)), (game.Total!.Value, game.Recent!.Value));
        Assert.Null(SteamLibrary.Game(Installed(flags), null)!.Total);
    }

    [Fact]
    public void Half_installed_games_and_tools_are_left_out()
    {
        Assert.Null(SteamLibrary.Game(Installed("1026"), null));
        Assert.Null(SteamLibrary.Game(Installed("4", "Steamworks Common Redistributables", "228980"), null));
        Assert.Null(SteamLibrary.Game(Installed("4", "Valheim Dedicated Server"), null));
        Assert.Null(SteamLibrary.Game(Installed("4", id: "7/0"), null));
        Assert.Null(SteamLibrary.Game("", null));
        Assert.Null(SteamLibrary.Game("\"AppState\" { \"appid\" \"70", null));
        Assert.Null(SteamLibrary.Account("}}} {"));
    }

    private static string Plugin([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src/Plugins/Masthead.Steam"));

    [Fact]
    public void Settings_are_grouped_named_in_Turkish_and_all_asked_for()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Plugin(), "plugin.json")));
        var root = json.RootElement;
        Assert.Equal("1.3", root.GetProperty("version").GetString());
        string[] groups = [.. root.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("id").GetString()!)];
        var settings = root.GetProperty("settings").EnumerateArray().ToArray();
        string module = File.ReadAllText(Path.Combine(Plugin(), "SteamModule.cs")) + File.ReadAllText(Path.Combine(Plugin(), "../Masthead.Games/GameShelf.cs"));
        Assert.All(settings, s =>
        {
            Assert.Contains(s.GetProperty("group").GetString()!, groups);
            Assert.False(string.IsNullOrWhiteSpace(s.GetProperty("names").GetProperty("tr").GetString()));
            string ask = s.TryGetProperty("type", out _) ? "Choice" : "IsOn";
            Assert.Contains($"{ask}(\"{s.GetProperty("id").GetString()}\")", module, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Equal(["finished-small", "played-notice", "break-reminder"],
            settings.Where(s => s.TryGetProperty("default", out var d) && d.ValueKind == JsonValueKind.False).Select(s => s.GetProperty("id").GetString()));
    }
}
