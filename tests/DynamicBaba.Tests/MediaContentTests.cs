using DynamicBaba.Core.Content;
using DynamicBaba.Core.Media;

namespace DynamicBaba.Tests;

public class MediaContentTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 26, 0, 0, 0, TimeSpan.Zero);
    private static readonly MediaTrack A = new("A", "Sanatçı", "Albüm 1"), B = new("B", "Sanatçı", "Albüm 2");

    private readonly MediaContent _content = new("now");
    private DateTimeOffset _now = Start;

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private MediaTimeline Sample(double position, double duration = 200, double age = 0) =>
        new(S(duration), S(position), _now - S(age));

    private IslandContent? Update(MediaTrack track, MediaTimeline? timeline, bool playing = true, byte[]? cover = null) =>
        _content.Update(new(track, timeline, playing), cover, _now);

    [Fact]
    public void Position_includes_age_of_the_sample() =>
        Assert.Equal(S(14), Update(A, Sample(10, age: 4))!.Timeline!.Position);

    [Fact]
    public void Periodic_updates_are_not_republished_but_seeks_are()
    {
        Update(A, Sample(10));
        _now += S(4.5);
        Assert.Null(Update(A, Sample(14.3)));
        _now += S(4.5);
        Assert.Equal(S(90), Update(A, Sample(90))!.Timeline!.Position);
    }

    [Fact]
    public void Pause_and_resume_continue_from_the_same_place()
    {
        var sample = Sample(10);
        Update(A, sample);
        _now += S(3);
        var paused = Update(A, sample, playing: false)!;
        Assert.Equal((S(13), 0.0), (paused.Timeline!.Position, paused.Timeline.Rate));
        Assert.Contains(paused.Actions!, a => a.Label == "Oynat");
        _now += S(60);
        Assert.Equal(S(13), Update(A, sample)!.Timeline!.Position);
    }

    [Fact]
    public void Timeline_may_arrive_before_the_new_title()
    {
        Update(A, Sample(190));
        _now += S(10);
        var early = Sample(0, 275);
        Update(A, early);
        _now += S(0.5);
        var c = Update(B, early)!;
        Assert.Equal(("B", S(275), S(0.5)), (c.Title, c.Timeline!.Duration, c.Timeline.Position));
    }

    [Fact]
    public void Old_position_is_not_shown_for_the_new_title()
    {
        var old = Sample(90);
        Update(A, old);
        _now += S(1);
        Assert.Null(Update(B, old)!.Timeline);
        _now += S(1);
        Assert.Equal(S(1), Update(B, Sample(1, 180))!.Timeline!.Position);
    }

    [Fact]
    public void Late_cover_is_published()
    {
        var sample = Sample(10);
        Assert.NotNull(Update(A, sample)!.Icon!.Glyph);
        byte[] cover = [1];
        Assert.Same(cover, Update(A, sample, cover: cover)!.Icon!.Png);
        Assert.Null(Update(A, sample, cover: cover));
    }

    [Fact]
    public void Forgotten_content_is_published_again()
    {
        var sample = Sample(10);
        Update(A, sample);
        _content.Forget();
        Assert.NotNull(Update(A, sample));
    }

    [Fact]
    public void Previous_cover_is_rejected_until_the_new_one_arrives()
    {
        var gate = new CoverGate();
        Assert.True(gate.Accept(A, [1], out _));
        Assert.False(gate.Accept(B, [1], out _));
        Assert.False(gate.Accept(B, [1], out _));
        Assert.True(gate.Accept(B, [2], out bool isNew));
        Assert.True(isNew);
        Assert.True(gate.Accept(B, [2], out isNew));
        Assert.False(isNew);
    }

    [Fact]
    public void Same_cover_is_fine_within_an_album()
    {
        var gate = new CoverGate();
        gate.Accept(A, [1], out _);
        Assert.True(gate.Accept(A with { Title = "A2" }, [1], out _));
        Assert.False(new CoverGate() is var g && g.Accept(A with { Album = "" }, [1], out _) && g.Accept(B with { Album = "" }, [1], out _));
    }

    [Theory]
    [InlineData("Spotify.exe", true)]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", true)]
    [InlineData("chrome.exe", false)]
    [InlineData("NotSpotify.exe", false)]
    [InlineData(null, false)]
    public void Recognizes_both_spotify_versions(string? id, bool expected) => Assert.Equal(expected, SpotifyApp.IsSource(id));
}
