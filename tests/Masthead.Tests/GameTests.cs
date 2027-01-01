using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Core.State;

namespace Masthead.Tests;

public class GameTests
{
    private static NotificationEntry Note(string module, string id = "1") => new(new(module, id), new(id, id), TimeSpan.FromSeconds(1.5));

    private static IslandStateMachine InGame(GameOptions allowed)
    {
        var m = new IslandStateMachine(new ContentOrder([]));
        m.SetGameOptions(allowed);
        m.SetHidden(HideReasons.Fullscreen, true);
        return m;
    }

    [Fact]
    public void Nothing_shows_in_a_game_unless_allowed()
    {
        var m = InGame(new());
        m.Notify(Note("volume"), transient: true);
        m.Notify(Note("notices"), dropWhenHidden: true);
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
    }

    [Fact]
    public void Allowed_volume_shows_and_the_island_hides_again()
    {
        var m = InGame(new(Volume: true, Brightness: true));
        m.Notify(Note("volume"), transient: true);
        Assert.Equal((IslandMode.Notification, "volume"), (m.Current.Mode, m.Current.Notification!.Key.ModuleId));
        m.NotificationExpired();
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.Notify(Note("indicators", "caps"), transient: true);
        m.Notify(Note("notices"), dropWhenHidden: true);
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.Notify(Note("indicators", "brightness"), transient: true);
        Assert.Equal(IslandMode.Notification, m.Current.Mode);
    }

    [Fact]
    public void Allowed_messages_do_not_allow_volume()
    {
        var m = InGame(new(Messages: true));
        m.Notify(Note("volume"), transient: true);
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.Notify(Note("notices"), dropWhenHidden: true);
        Assert.Equal(IslandMode.Notification, m.Current.Mode);
    }

    [Fact]
    public void Waiting_notification_survives_the_volume_shown_in_a_game()
    {
        var m = InGame(new(Volume: true));
        m.Notify(Note("timer"));
        m.Notify(Note("volume"), transient: true);
        Assert.Equal("volume", m.Current.Notification!.Key.ModuleId);
        m.NotificationExpired();
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.SetHidden(HideReasons.Fullscreen, false);
        Assert.Equal((IslandMode.Notification, "timer"), (m.Current.Mode, m.Current.Notification!.Key.ModuleId));
    }

    [Fact]
    public void User_hidden_island_stays_hidden_and_mouse_does_not_open_it()
    {
        var m = InGame(new(true, true));
        m.SetHidden(HideReasons.User, true);
        m.Notify(Note("volume"), transient: true);
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.SetHovered(true);
        m.SetHidden(HideReasons.User, false);
        m.SetHidden(HideReasons.Fullscreen, false);
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
    }

    [Fact]
    public void Volume_and_brightness_are_separate_choices()
    {
        Assert.False(new GameOptions(Volume: true).Shows(Note("indicators", "brightness") with { Transient = true }));
        Assert.False(new GameOptions(Brightness: true).Shows(Note("volume") with { Transient = true }));
    }

    [Fact]
    public void Island_beside_the_game_does_not_show_what_the_game_screen_shows()
    {
        var m = new IslandStateMachine(new ContentOrder([]));
        var allowed = new GameOptions(Messages: true);
        m.Notify(Note("notices"));
        Assert.Equal((IslandMode.Closed, null), (m.Current.BesideGame(allowed).Mode, m.Current.BesideGame(allowed).Notification));
        Assert.Equal(IslandMode.Notification, m.Current.InGame(allowed).Mode);
        Assert.Equal(IslandMode.Notification, m.Current.BesideGame(new()).Mode);
        // İzin verilmeyen ses ötekinde görünmeye devam eder.
        m.Notify(Note("volume"), transient: true);
        Assert.Equal("volume", m.Current.BesideGame(allowed).Notification!.Key.ModuleId);
        Assert.Equal("notices", m.Current.InGame(allowed).Notification!.Key.ModuleId);
        Assert.Null(m.Current.BesideGame(new(true, true)).Notification);
    }

    [Fact]
    public void Quality_is_saved_and_unknown_rate_means_the_screen_rate()
    {
        Assert.Equal(QualityOptions.Best, IslandSettings.Parse("{}")!.Quality);
        Assert.Equal(0, IslandSettings.Parse("{\"maxFps\":7}")!.Quality.Fps);
        foreach (var quality in new[] { QualityOptions.Performance, QualityOptions.Balanced, new QualityOptions(30, true, false) })
            Assert.Equal(quality, IslandSettings.Parse((IslandSettings.Empty with { Quality = quality }).Serialize())!.Quality);
    }

    [Theory]
    [InlineData(144, 60, 60)]
    [InlineData(144, 30, 30)]
    [InlineData(60, 60, 60)]
    [InlineData(60, 120, 60)]
    [InlineData(144, 0, 144)]
    public void Frames_are_limited_on_average(int screen, int limit, int expected)
    {
        var pacer = new Masthead.Core.Animation.FramePacer();
        int drawn = Enumerable.Range(0, screen * 2).Count(i => pacer.IsDue(5 + (double)i / screen, limit));
        Assert.InRange(drawn / 2.0, expected - 1, expected + 1);
    }

    /// <summary>Ada bütün ekranlardayken yalnızca oyunun ekranındaki gizlenir; ses onda da görünmeli.</summary>
    [Fact]
    public void Screen_with_the_game_shows_only_what_is_allowed()
    {
        var m = new IslandStateMachine(new ContentOrder([]));
        Assert.Equal(IslandMode.Hidden, m.Current.InGame(new(true, true)).Mode);
        m.Notify(Note("timer"));
        m.Notify(Note("volume"), transient: true);
        var game = m.Current.InGame(new(Volume: true));
        Assert.Equal((IslandMode.Notification, "volume"), (game.Mode, game.Notification!.Key.ModuleId));
        Assert.Null(game.Under);
        Assert.Equal(IslandMode.Hidden, m.Current.InGame(new()).Mode);
    }

    [Fact]
    public void Choice_is_saved_and_off_by_default()
    {
        Assert.Equal(new GameOptions(), IslandSettings.Parse("{}")!.Game);
        foreach (var choice in new GameOptions[] { new(true), new(false, true), new(true, true), new(Brightness: true) { OnlyThere = true }, new() { Quiet = false }, new() { Auto = false, Island = GameIsland.Slim, Announce = false } })
            Assert.Equal(choice, IslandSettings.Parse((IslandSettings.Empty with { Game = choice }).Serialize())!.Game);
    }

    private static readonly ScreenApp Game = new(7, "Metin2"), Video = new(3);

    [Fact]
    public void Game_hides_the_island_only_on_its_own_screen_and_only_while_the_mode_is_on()
    {
        var play = new GamePlay();
        var options = new GameOptions();
        Assert.Equal((false, false), (play.IsOn(options), play.IsPlaying));
        play.Set("a", Game with { Full = false });
        Assert.Equal((GameIsland.Hidden, GameIsland.Normal), (play.Island("a", options), play.Island("b", options)));
        Assert.Equal(GameIsland.Slim, play.Island("a", options with { Island = GameIsland.Slim }));
        Assert.Equal((GameIsland.Normal, false), (play.Island("a", options with { Auto = false }), play.IsOn(options with { Auto = false })));
    }

    [Fact]
    public void Full_screen_video_hides_the_island_without_game_mode()
    {
        var play = new GamePlay();
        var options = new GameOptions { Auto = false, Island = GameIsland.Normal };
        play.Set("a", Video);
        Assert.Equal((GameIsland.Hidden, false, true), (play.Island("a", options), play.IsOn(options), play.IsBusy(options)));
        Assert.False(play.Tells(Video, options));
    }

    [Fact]
    public void Turning_it_off_lasts_for_that_game_only()
    {
        var play = new GamePlay();
        var options = new GameOptions();
        play.Set("a", Game);
        Assert.False(play.Toggle(options, "a"));
        // Oyundan çıkıp dönmek seçimi bozmaz; göstergeler için oyun hâlâ oyundur.
        play.Set("a", null);
        play.Set("a", Game);
        Assert.Equal((false, GameIsland.Normal, true, false), (play.IsOn(options), play.Island("a", options), play.IsPlaying, play.IsBusy(options)));
        play.Set("a", new(8, "Half-Life"));
        Assert.True(play.IsOn(options));
    }

    [Fact]
    public void Turned_on_without_a_game_it_covers_the_given_screen_until_turned_off()
    {
        var play = new GamePlay();
        var options = new GameOptions { Auto = false };
        Assert.True(play.Toggle(options, "a"));
        Assert.Equal((GameIsland.Hidden, GameIsland.Normal, true), (play.Island("a", options), play.Island("b", options), play.IsPlaying));
        Assert.False(play.Toggle(options, "a"));
        Assert.Equal((GameIsland.Normal, false), (play.Island("a", options), play.IsPlaying));
    }

    [Fact]
    public void Each_game_is_announced_once()
    {
        var play = new GamePlay();
        var options = new GameOptions();
        play.Set("a", Game);
        Assert.True(play.Tells(Game, options));
        Assert.False(play.Tells(Game with { Scaled = true }, options));
        Assert.False(play.Tells(new(8, "Half-Life"), options with { Announce = false }));
        // Kullanıcı kapatıp açınca düğme zaten söyler.
        play.Set("a", new(9, "CS"));
        play.Toggle(options, "a");
        play.Toggle(options, "a");
        Assert.False(play.Tells(play.Game, options));
    }

    [Fact]
    public void Announcement_shows_alone_and_messages_stay_out_of_a_simple_island()
    {
        var m = new IslandStateMachine(new ContentOrder([]));
        m.Notify(GameNotice.Build(on: true, "Metin2"), transient: true);
        Assert.Equal((IslandMode.Notification, "Metin2"), (m.Current.InGame(new()).Mode, m.Current.InGame(new()).Notification!.Content.Text));
        Assert.Equal(IslandMode.Hidden, m.Current.InGame(new() { Announce = false }).Mode);
        m.NotificationExpired();
        m.Notify(Note("notices"));
        Assert.Equal((IslandMode.Closed, null), (m.Current.Slim(new()).Mode, m.Current.Slim(new()).Notification));
        Assert.Equal(IslandMode.Notification, m.Current.Slim(new(Messages: true)).Mode);
        m.TogglePinned();
        Assert.Equal((IslandMode.Expanded, IslandMode.Closed), (m.Current.Mode, m.Current.Slim(new()).Mode));
    }

    [Theory]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Blender\blender.exe", true)]
    [InlineData(@"C:\Riot Games\League of Legends\LeagueClientUx.exe", true)]
    [InlineData(@"C:\Riot Games\League of Legends\Game\League of Legends.exe", false)]
    public void Tools_and_launchers_are_not_games(string path, bool tool) => Assert.Equal(tool, GameRule.IsTool(path));

    [Theory]
    [InlineData("METIN2", "METIN2")]
    [InlineData("Minecraft 1.21 - Tek oyunculu", "Minecraft 1.21")]
    [InlineData("Counter-Strike 2", "Counter-Strike 2")]
    [InlineData("  ", "program")]
    public void Game_name_comes_from_its_window(string title, string expected) => Assert.Equal(expected, GameRule.Name(title, "program"));

    [Fact]
    public void Users_choice_of_games_wins_and_is_saved_only_when_it_differs()
    {
        var chosen = GamePrograms.None.Set(@"C:\a.exe", game: true, known: false).Set(@"C:\b.exe", game: false, known: true);
        Assert.Equal((true, false, null), (chosen.Choice(@"c:\A.exe"), chosen.Choice(@"C:\b.exe"), chosen.Choice(@"C:\c.exe")));
        var read = IslandSettings.Parse((IslandSettings.Empty with { GamePrograms = chosen, GameShortcut = Shortcut.Default }).Serialize())!;
        Assert.Equal((chosen.Games.Single(), chosen.Others.Single(), Shortcut.Default), (read.GamePrograms.Games.Single(), read.GamePrograms.Others.Single(), read.GameShortcut));
        chosen = chosen.Set(@"C:\A.exe", game: false, known: false).Set(@"C:\b.exe", game: true, known: true);
        Assert.Empty(chosen.Games.Concat(chosen.Others));
        Assert.Null(IslandSettings.Parse("{}")!.GameShortcut);
    }

    /// <summary>Steam klasöründeki program yalnızca tam ekranda oyun sayılır; penceredeki için seçim hep tutulmalı.</summary>
    [Fact]
    public void Choice_is_kept_when_the_game_is_known_only_in_full_screen()
    {
        var chosen = GamePrograms.None.Set(@"C:\a.exe", game: true, known: null);
        Assert.Equal((true, false), (chosen.Choice(@"C:\a.exe"), chosen.Set(@"C:\a.exe", game: false, known: null).Choice(@"C:\a.exe")));
    }

    [Theory]
    [InlineData(@"D:\SteamLibrary\steamapps\common\PEAK\PEAK.exe", true)]
    [InlineData(@"C:\XboxGames\Minecraft for Windows\Content\Minecraft.Windows.exe", true)]
    [InlineData(@"C:\Program Files\Zen Browser\zen.exe", false)]
    public void Games_are_known_by_their_stores_folder(string path, bool game) => Assert.Equal(game, GameRule.IsInGameFolder(path));

    /// <summary>Lossless Scaling'in görüntüsü oyundan çıkınca 0,1-0,3 sn daha durur (günlükte görüldü).</summary>
    [Fact]
    public void Program_opened_over_a_scaled_game_is_not_the_game()
    {
        var game = new ScreenApp(7, "METIN2", Scaled: true);
        Assert.True(GameRule.IsStillScaled(game, front: 8, known: false));
        Assert.False(GameRule.IsStillScaled(game, front: 7, known: false));
        Assert.False(GameRule.IsStillScaled(game, front: 8, known: true));
        Assert.False(GameRule.IsStillScaled(null, front: 8, known: false));
        Assert.False(GameRule.IsStillScaled(new(7), front: 8, known: false));
    }

    [Fact]
    public void Game_quality_never_raises_the_usual_one_and_is_saved()
    {
        Assert.Equal(QualityOptions.Best, QualityOptions.Best.InGame(0));
        Assert.Equal(new(30, false, false), QualityOptions.Best.InGame(30));
        Assert.Equal(new(30, false, false), new QualityOptions(30).InGame(60));
        Assert.Equal(new(60, false, false), new QualityOptions(120).InGame(60));
        Assert.Equal((0, 0), (IslandSettings.Parse("{}")!.Game.MaxFps, IslandSettings.Parse("{\"maxFpsInGames\":7}")!.Game.MaxFps));
        Assert.Equal(30, IslandSettings.Parse((IslandSettings.Empty with { Game = new() { MaxFps = 30 } }).Serialize())!.Game.MaxFps);
    }

    [Fact]
    public void Unreachable_server_is_tried_less_and_less()
    {
        var most = TimeSpan.FromMinutes(30);
        Assert.Equal([1, 2, 4, 8, 16, 30, 30], Enumerable.Range(1, 7).Select(n => RetryRule.After(n, most).TotalMinutes));
        Assert.Equal(most, RetryRule.After(int.MaxValue, most));
    }
}
