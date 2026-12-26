using Masthead.Core.Audio;
using Masthead.Core.Content;
using Masthead.Core.Media;
using Masthead.Core.State;

namespace Masthead.Tests;

public class LyricsTests
{
    private const string Lrc = "[ar:Biri]\n[00:10.50] ikinci\r\n[00:01.00][00:20.00] nakarat\n[00:15]\nzamansız";
    private static readonly ContentKey Song = new("spotify", "now"), Volume = new("volume", "volume"), Sonar = new("sonar", "mixer"), Apps = new("apps", "apps");

    [Fact]
    public void Parses_sorted_lines_and_repeated_times()
    {
        var lyrics = Lyrics.Parse(Lrc)!;
        Assert.Equal([(1.0, "nakarat"), (10.5, "ikinci"), (15, ""), (20, "nakarat")], lyrics.Lines.Select(l => (l.At.TotalSeconds, l.Text)));
        Assert.Equal([-1, 0, 1, 3], new[] { 0.9, 1, 14.9, 500 }.Select(s => lyrics.IndexAt(TimeSpan.FromSeconds(s))));
        Assert.Null(Lyrics.Parse("düz söz"));
        Assert.Null(Lyrics.Parse(null));
        Assert.Null(Lyrics.Parse("[00:01.00]"));
    }

    [Fact]
    public void Picks_the_version_with_the_closest_length()
    {
        const string json = """
            [{"duration":200,"syncedLyrics":"[00:01.00] uzak"},{"duration":181.5,"syncedLyrics":"[00:01.00] yakın"},
             {"duration":180,"syncedLyrics":null},{"duration":182,"syncedLyrics":"[00:01.00] az uzak"},{"syncedLyrics":"[00:01.00] süresiz"}]
            """;
        Assert.Equal("yakın", LrcLib.Pick(json, TimeSpan.FromSeconds(180))!.Lines[0].Text);
        Assert.Equal("yakın", LrcLib.Pick(json, TimeSpan.FromSeconds(177))!.Lines[0].Text);
        Assert.Null(LrcLib.Pick(json, TimeSpan.FromSeconds(100)));
        Assert.Null(LrcLib.Pick("{}", TimeSpan.FromSeconds(100)));
    }

    [Fact]
    public void Sends_only_title_and_artist()
    {
        Assert.Equal("?track_name=A%26B&artist_name=%C3%87a%C4%9Fr%C4%B1", LrcLib.Search("A&B", "Çağrı").Query);
        Assert.Equal(["Song - Remastered 2011", "Song"], LrcLib.Titles("Song - Remastered 2011"));
        Assert.Equal(["Song (feat. X)", "Song"], LrcLib.Titles("Song (feat. X)"));
        Assert.Equal(["Song"], LrcLib.Titles("Song"));
        Assert.Equal("Biri", LrcLib.MainArtist("Biri, Öteki"));
    }

    [Fact]
    public void Tries_the_first_artist_after_the_whole_name()
    {
        Assert.Equal(["Biri & Öteki", "Biri"], LrcLib.Artists("Biri & Öteki"));
        Assert.Equal(["Biri ve Öteki", "Biri"], LrcLib.Artists("Biri ve Öteki, Üçüncü"));
        Assert.Equal(["Biri"], LrcLib.Artists("Biri"));
    }

    [Theory]
    [InlineData("Spotify.exe", "", "", 30, false, true)]
    [InlineData("F0DC299D809B9700", "Artist", "", 3, true, true)] // Zen ve Firefox'ta YouTube Music
    [InlineData("MSEdge", "Artist", "Album", 3, false, true)]
    [InlineData("F0DC299D809B9700", "Channel", "", 3, false, false)] // YouTube videosu
    [InlineData("F0DC299D809B9700", "", "", 3, true, false)]
    [InlineData("F0DC299D809B9700", "Podcast", "Show", 40, true, false)]
    [InlineData("F0DC299D809B9700", "Artist", "", null, true, false)]
    public void Only_songs_are_looked_up(string app, string artist, string album, int? minutes, bool square, bool expected) =>
        Assert.Equal(expected, SongRule.IsSong(app, new("Title", artist, album), minutes is { } m ? TimeSpan.FromMinutes(m) : null, square));

    [Theory]
    [InlineData(544, 544, true)]
    [InlineData(300, 298, true)]
    [InlineData(320, 180, false)]
    [InlineData(480, 360, false)]
    [InlineData(0, 0, false)]
    public void Video_thumbnails_are_not_square(uint width, uint height, bool square) => Assert.Equal(square, SongRule.IsSquare(width, height));

    [Fact]
    public void The_same_cover_is_accepted_once_the_song_has_settled()
    {
        var gate = new CoverGate();
        byte[] cover = [1, 2, 3];
        Assert.True(gate.Accept(new("One", "Artist", ""), cover, out _));
        Assert.False(gate.Accept(new("Two", "Artist", ""), cover, out _));
        Assert.True(gate.Accept(new("Two", "Artist", ""), cover, out bool isNew, settled: true));
        Assert.True(isNew);
    }

    [Theory]
    [InlineData(LyricsMode.Off, false, false)]
    [InlineData(LyricsMode.PanelOnly, false, false)]
    [InlineData(LyricsMode.WhenClear, false, true)]
    [InlineData(LyricsMode.WhenClear, true, false)]
    [InlineData(LyricsMode.Always, true, true)]
    public void Closed_lyrics_follow_the_setting(LyricsMode mode, bool covered, bool shown)
    {
        var m = new IslandStateMachine(new ContentOrder([]), lyrics: new(mode, LyricsPlace.Left));
        m.SetCovered(covered);
        m.Publish(Song, Playing(true));
        Assert.Equal((shown, LyricsPlace.Left), (m.Current.ClosedLyrics is not null, m.Current.LyricsPlace));
        m.TogglePinned();
        Assert.Null(m.Current.ClosedLyrics);
        Assert.Equal(mode != LyricsMode.Off, m.Current.Companion is not null);
        m.TogglePinned();
        m.Publish(Song, Playing(false));
        Assert.Null(m.Current.ClosedLyrics);
    }

    private static IslandContent Playing(bool playing) => new("now", "Şarkı", Layout: IslandLayout.Media, Playing: playing,
        Lyrics: Lyrics.Parse(Lrc), Timeline: new(TimeSpan.FromMinutes(3), TimeSpan.Zero, playing ? 1 : 0));

    [Fact]
    public void App_volumes_follow_the_volume_page_into_sonar()
    {
        var m = new IslandStateMachine(new ContentOrder([]));
        var apps = AppVolumeContent.Build([new("zen", "Zen", 0.5, false, false), new("spotify", "Spotify", 1, true, true)])!;
        Assert.Equal(["Spotify", "Zen"], apps.Sliders!.Select(s => s.Label));
        Assert.Equal("spotify", AppVolumeContent.MutedApp(apps.Sliders![0].Action!.Id));
        m.Publish(Apps, apps);
        m.Publish(Volume, VolumeContent.Build(new("Hoparlör", 0.5, false)));
        m.TogglePinned();
        Assert.Equal([Volume], m.Current.Contents.Select(c => c.Key));
        Assert.Equal(Apps, m.Current.Companion!.Key);
        m.Publish(Sonar, new("mixer", "Sonar", PanelOnly: true, Replaces: Volume));
        Assert.Equal([Sonar], m.Current.Contents.Select(c => c.Key));
        Assert.Equal(Apps, m.Current.Companion!.Key);
        m.TogglePinned();
        Assert.Null(m.Current.Companion);
    }

    [Fact]
    public void Media_source_stays_until_it_stops_and_another_starts()
    {
        const string spotify = "Spotify.exe", browser = "browser";
        static MediaSource[] All(bool s, bool b) => [new(browser, b), new(spotify, s)];
        var sources = new MediaSources();
        sources.Update(All(false, false));
        Assert.Equal((spotify, true), (sources.Current, sources.All.Count == 2));
        sources.Update(All(true, false));
        Assert.False(sources.Update(All(true, true)));
        Assert.True(sources.Select(browser));
        Assert.Equal(browser, sources.Current);
        Assert.False(sources.Update(All(true, false)));
        Assert.False(sources.Update(All(false, false)));
        Assert.True(sources.Update(All(true, false)));
        Assert.Equal(spotify, sources.Current);
        Assert.True(sources.Update([new(browser, false)]));
        Assert.False(sources.Select(spotify));
        Assert.True(sources.Update([]));
        Assert.Null(sources.Current);
    }

    [Fact]
    public void Panel_opens_on_the_playing_song_without_forgetting_the_last_page()
    {
        var m = new IslandStateMachine(new ContentOrder([]), page: Volume);
        ContentKey Shown() => m.Current.Contents[m.Current.PageIndex].Key;
        m.Publish(Volume, VolumeContent.Build(new("Hoparlör", 0.5, false)));
        m.Publish(Song, Playing(true));
        m.TogglePinned();
        Assert.Equal((Song, Volume), (Shown(), m.LastPage));
        m.Publish(Song, Playing(false)); // Açıkken duraklatınca sayfa değişmez.
        Assert.Equal(Song, Shown());
        m.TogglePinned();
        m.TogglePinned();
        Assert.Equal(Volume, Shown());
        m.TogglePinned();
        m.Publish(Song, Playing(true));
        m.TogglePinned();
        m.ScrollPage(m.Current.PageIndex == 0 ? 1 : -1);
        m.Publish(Song, Playing(true));
        Assert.Equal(Volume, Shown());
    }

    [Fact]
    public void Panel_opens_on_the_pill_under_the_mouse()
    {
        ContentKey clock = new("clock", "now"), steam = new("downloads", "progress"), mail = new("mail", "1");
        var m = new IslandStateMachine(new ContentOrder([steam, Song, clock]), idle: clock, page: Volume);
        ContentKey Hover(ContentKey? over)
        {
            m.SetHovered(false);
            m.SetHovered(true, over);
            var page = m.Current.Page!.Key;
            m.SetHovered(false);
            return page;
        }
        m.Publish(clock, new("now", "12:00"));
        m.Publish(Volume, VolumeContent.Build(new("Hoparlör", 0.5, false)));
        Assert.Equal(Volume, Hover(clock)); // Saatin üstünde hatırlanan sayfa açılır.
        m.Publish(steam, new("progress", "Oyun", Progress: 0.4));
        m.Publish(Song, Playing(true));
        Assert.Equal((steam, Song), (m.Current.Main!.Key, m.Current.Mini!.Key));
        Assert.Equal((steam, Song, Song), (Hover(steam), Hover(Song), Hover(null)));
        Assert.Equal(Volume, m.LastPage);

        // Bildirimin yanındaki küçük hap kendi sayfasını, bildirimin kendisi bildirimi açar.
        void Notify() => m.Notify(new(mail, new("1", "Mesaj"), TimeSpan.FromSeconds(5)));
        Notify();
        Assert.Equal(steam, Hover(steam));
        Notify();
        m.SetHovered(true);
        Assert.True(m.Current.ShowsNotificationPage);
    }

    [Fact]
    public void Sources_that_do_not_fit_are_grouped()
    {
        Assert.Equal((1, ..4), (SourceGroups.Count(4), SourceGroups.Shown(0, 4)));
        Assert.Equal((2, ..3, 2..5), (SourceGroups.Count(5), SourceGroups.Shown(0, 5), SourceGroups.Shown(1, 5)));
        Assert.Equal((0, 1, 2), (SourceGroups.Of(2, 7), SourceGroups.Of(3, 7), SourceGroups.Of(6, 7)));
        Assert.Equal((3, 0), (SourceGroups.Count(7), SourceGroups.Of(-1, 7)));
    }

    [Fact]
    public void Lyrics_settings_round_trip()
    {
        var lyrics = new LyricsSettings(LyricsMode.WhenClear, LyricsPlace.Right);
        Assert.Equal(lyrics, IslandSettings.Parse(new IslandSettings([], null, [], Lyrics: lyrics).Serialize())!.Lyrics);
        Assert.Null(IslandSettings.Parse("{}")!.Lyrics);
        Assert.Equal(LyricsSettings.Default, IslandSettings.Parse("""{"lyricsMode":"Yok"}""")!.Lyrics);
    }
}
