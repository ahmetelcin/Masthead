using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;

namespace DynamicBaba.Tests;

public class DragTests
{
    private sealed class ManualTime : TimeProvider
    {
        private long _now = 1;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _now;
        public void Advance(double seconds) => _now += TimeSpan.FromSeconds(seconds).Ticks;
    }

    private static readonly ContentKey Mixer = new("sonar", "mix"), Song = new("spotify", "now");
    private static readonly ControlRef Game = new(Mixer, "game"), Seek = new(Song);

    private readonly ManualTime _time = new();
    private readonly IslandStateMachine _m;
    private readonly List<string> _sent = [];

    public DragTests()
    {
        _m = new(new ContentOrder([Mixer, Song]), _time);
        _m.SliderChanged += (_, id, v) => _sent.Add($"{id}={v}");
        _m.Seeked += (_, p) => _sent.Add($"seek={p.TotalSeconds}");
        PublishMixer(0.2);
        PublishSong("Şarkı", 10);
        _m.SetHovered(true);
    }

    private void PublishMixer(double game) =>
        _m.Publish(Mixer, new("mix", "Sonar", Sliders: [new("game", "Oyun", game), new("chat", "Sohbet", 0.5)]));

    private void PublishSong(string title, double position, bool canSeek = true) => _m.Publish(Song, new("now", title,
        Timeline: new(TimeSpan.FromSeconds(200), TimeSpan.FromSeconds(position), CanSeek: canSeek)));

    private double GameValue => _m.Current.Contents[0].Content.Sliders![0].Value;

    private double SongPosition
    {
        get
        {
            var e = _m.Current.Contents[1];
            return e.Content.Timeline!.PositionAt(_time.GetElapsedTime(e.ReceivedAt)).TotalSeconds;
        }
    }

    [Fact]
    public void Slider_sends_every_step_and_the_last_value_once()
    {
        Assert.True(_m.BeginDrag(Game));
        _m.MoveDrag(0.3);
        _m.MoveDrag(0.4);
        _m.EndDrag(0.4);
        Assert.Equal([$"game={0.3}", $"game={0.4}"], _sent);
        Assert.Null(_m.Current.Drag);
    }

    [Fact]
    public void Seek_is_sent_only_on_release()
    {
        Assert.True(_m.BeginDrag(Seek));
        _m.MoveDrag(0.3);
        Assert.Empty(_sent);
        _m.EndDrag(0.5);
        Assert.Equal(["seek=100"], _sent);
    }

    [Fact]
    public void Seek_needs_module_support()
    {
        PublishSong("Şarkı", 10, canSeek: false);
        Assert.False(_m.BeginDrag(Seek));
        Assert.False(_m.BeginDrag(new(Mixer)));
        Assert.False(_m.BeginDrag(new(Mixer, "yok")));
    }

    [Fact]
    public void Island_stays_open_while_dragging()
    {
        _m.BeginDrag(Game);
        _m.SetHovered(false);
        Assert.Equal(IslandMode.Expanded, _m.Current.Mode);
        _m.EndDrag(0.4);
        Assert.Equal(IslandMode.Split, _m.Current.Mode);
    }

    [Fact]
    public void Drag_cannot_start_on_closed_island()
    {
        _m.SetHovered(false);
        Assert.False(_m.BeginDrag(Game));
    }

    [Theory]
    [InlineData("removed")]
    [InlineData("moduleClosed")]
    [InlineData("hidden")]
    [InlineData("captureLost")]
    [InlineData("trackChanged")]
    [InlineData("seekDisabled")]
    public void Drag_is_cancelled_without_sending(string reason)
    {
        _m.BeginDrag(Seek);
        switch (reason)
        {
            case "removed": _m.Remove(Song); break;
            case "moduleClosed": _m.RemoveModule(Song.ModuleId); break;
            case "hidden": _m.SetHidden(HideReasons.Fullscreen, true); break;
            case "captureLost": _m.CancelDrag(); break;
            case "trackChanged": PublishSong("Sonraki", 0); break;
            case "seekDisabled": PublishSong("Şarkı", 10, canSeek: false); break;
        }
        Assert.Null(_m.Current.Drag);
        _m.EndDrag(0.5); // Geç gelen fare olayı etkisiz kalmalı.
        Assert.Empty(_sent);
    }

    [Fact]
    public void Removed_slider_cancels_but_other_updates_do_not()
    {
        _m.BeginDrag(Game);
        PublishMixer(0.3);
        PublishSong("Sonraki", 0);
        Assert.Equal(Game, _m.Current.Drag);
        _m.Publish(Mixer, new("mix", "Sonar", Sliders: [new("chat", "Sohbet", 0.5)]));
        Assert.Null(_m.Current.Drag);
    }

    [Fact]
    public void Stale_values_do_not_move_released_slider()
    {
        _m.BeginDrag(Game);
        _m.EndDrag(0.8);
        Assert.Equal(0.8, GameValue);
        foreach (double echo in new[] { 0.3, 0.8, 0.5 }) // Yoldaki ara değerler.
        {
            PublishMixer(echo);
            Assert.Equal(0.8, GameValue);
        }
        PublishMixer(0.8);
        _time.Advance(1.1);
        _m.ReleaseHeld();
        Assert.False(_m.HasHeldValues);
        PublishMixer(0.1); // Artık modülün sözü geçer.
        Assert.Equal(0.1, GameValue);
    }

    [Fact]
    public void Ignored_change_falls_back_to_module_value()
    {
        _m.BeginDrag(Game);
        _m.EndDrag(0.8);
        _time.Advance(1.5);
        _m.ReleaseHeld();
        Assert.Equal(0.8, GameValue);
        _time.Advance(1.6);
        _m.ReleaseHeld();
        Assert.Equal(0.2, GameValue);
    }

    [Fact]
    public void Released_seek_keeps_running_over_stale_position()
    {
        _m.BeginDrag(Seek);
        _m.EndDrag(0.5);
        _time.Advance(0.5);
        PublishSong("Şarkı", 10.5);
        Assert.Equal(100.5, SongPosition, 3);
        _time.Advance(0.6);
        PublishSong("Şarkı", 101);
        Assert.False(_m.HasHeldValues);
        Assert.Equal(101, SongPosition, 3);
    }

    [Fact]
    public void New_track_drops_held_position()
    {
        _m.BeginDrag(Seek);
        _m.EndDrag(0.5);
        PublishSong("Sonraki", 0);
        Assert.Equal(0, SongPosition, 3);
    }
}
