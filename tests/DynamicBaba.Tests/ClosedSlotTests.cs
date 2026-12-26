using DynamicBaba.GHelper;
using DynamicBaba.Core.Audio;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Power;
using DynamicBaba.Core.State;
using DynamicBaba.SteelSeries;

namespace DynamicBaba.Tests;

public class ClosedSlotTests
{
    private static readonly ContentKey Clock = new("clock", "now"), Battery = new("battery", "battery"), Song = new("spotify", "now"), Timer = new("test", "timer");
    private readonly IslandStateMachine _m = new(new ContentOrder([]), idle: Clock);

    public ClosedSlotTests()
    {
        _m.Publish(Clock, new("now", "14:32", Facts: [new(ClosedSlot.Time, "14:32"), new(ClosedSlot.Date, "26 Aralık")]));
        _m.Publish(Battery, BatteryContent.Build(new(80, PowerState.Holding)));
        _m.Publish(Earbuds, EarbudContent.Build(new(90, 85))!);
    }

    private static readonly ContentKey Earbuds = new("sonar", EarbudContent.ContentId);

    private static IslandContent Music(bool playing = true) => new("now", "Yalan", Icon: new("\uE8D6"), Layout: IslandLayout.Media, Playing: playing);

    private static (string?, string?, string?) Texts(ClosedFace f) => (f.Left?.Text, f.Center?.Text, f.Right?.Text);

    [Fact]
    public void Idle_island_shows_the_chosen_facts()
    {
        Assert.Equal(("%80", "14:32", "%85"), Texts(_m.Current.Face!));
        _m.SetLayouts(ClosedLayouts.Default with { Idle = new(ClosedSlot.Empty, ClosedSlot.Date, ClosedSlot.Cpu) });
        Assert.Equal((null, "26 Aralık", null), Texts(_m.Current.Face!));
        Assert.Null(_m.Current.Face!.Right);
    }

    [Fact]
    public void Missing_source_leaves_its_slot_out()
    {
        _m.Publish(Battery, BatteryContent.Build(new(80, PowerState.Holding)));
        _m.Publish(Earbuds, EarbudContent.Build(new(null, null))!);
        Assert.Null(_m.Current.Face!.Right);
        _m.Remove(Battery);
        Assert.Equal((null, "14:32", null), Texts(_m.Current.Face!));
    }

    [Fact]
    public void Music_has_its_own_slots()
    {
        _m.Publish(Song, Music());
        var face = _m.Current.Face!;
        Assert.Equal((ClosedSlot.Cover, "Yalan", true), (face.Left!.Slot, face.Center!.Text, face.Right!.Playing));
        _m.Publish(Song, Music(playing: false));
        Assert.False(_m.Current.Face!.Right!.Playing);
        _m.Remove(Song);
        Assert.Equal("14:32", _m.Current.Face!.Center!.Text);
    }

    [Fact]
    public void Other_activities_keep_their_own_pill()
    {
        _m.Publish(Timer, new("timer", "Geri sayım"));
        Assert.Null(_m.Current.Face);
    }

    [Fact]
    public void Notification_moves_music_to_the_small_pill()
    {
        var note = new NotificationEntry(new("n", "1"), new("1", "Ayşe"), TimeSpan.FromSeconds(3));
        _m.Notify(note);
        Assert.Null(_m.Current.Mini);
        _m.NotificationExpired();
        _m.Publish(Song, Music());
        _m.Notify(note);
        Assert.Equal((IslandMode.Notification, Song), (_m.Current.Mode, _m.Current.Mini!.Key));
        Assert.Equal((ClosedSlot.Cover, ClosedSlot.Bars), (_m.Current.MiniFace!.Left!.Slot, _m.Current.MiniFace.Right!.Slot));
        _m.NotificationExpired();
        Assert.Null(_m.Current.Mini);
        Assert.Equal(Song, _m.Current.Main!.Key);
    }

    [Fact]
    public void Layout_change_is_reported_once()
    {
        int changed = 0;
        _m.LayoutsChanged += () => changed++;
        var next = ClosedLayouts.Default with { Idle = new(ClosedSlot.Cpu, ClosedSlot.Time, ClosedSlot.Mode) };
        _m.SetLayouts(next);
        _m.SetLayouts(next with { });
        Assert.Equal(1, changed);
        Assert.True(next.Contains(ClosedSlot.Cpu));
        Assert.False(next.Contains(ClosedSlot.Volume));
    }

    [Fact]
    public void Modules_offer_short_facts()
    {
        Assert.Equal(["Turbo", "76°"], AsusContent.Build("Turbo", new(76, 51, false, 0, 0), false)!.Facts!.Select(f => f.Text));
        var volume = new VolumeState("Hoparlör", 0.64, false);
        Assert.Equal("%64", VolumeContent.Build(volume).Facts![0].Text);
        Assert.Equal("Sessiz", VolumeContent.Build(volume with { Muted = true }).Facts![0].Text);
        Assert.Null(ContentRules.Normalize(new("a", "a", Facts: [new(ClosedSlot.Time, " ")]))!.Facts);
    }
}
