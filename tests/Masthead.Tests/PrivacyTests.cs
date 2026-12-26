using Masthead.Core.Content;
using Masthead.Core.Privacy;
using Masthead.Core.State;

namespace Masthead.Tests;

public class PrivacyTests
{
    private static readonly ContentKey Clock = new("clock", "now");
    private static readonly SensorApp Mic = new("discord", "Discord", SensorUse.Microphone), Cam = new("discord", "Discord", SensorUse.Camera), Zoom = new("zoom", "Zoom", SensorUse.Camera);

    [Fact]
    public void App_using_both_is_one_row()
    {
        var content = PrivacyContent.Build(PrivacyContent.Merge([Zoom, Mic, Cam]))!;
        Assert.Equal([("Discord", "Mikrofon ve kamera"), ("Zoom", "Kamera")], content.Rows!.Select(r => (r.Label, r.Note)));
        Assert.Equal(SensorUse.Microphone | SensorUse.Camera, content.Sensors);
    }

    [Fact]
    public void Start_of_use_is_announced_once()
    {
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        var alerts = new SensorAlerts();
        Assert.Null(alerts.Check([Zoom], now)); // Ada açıldığında zaten sürüyordu.
        var notice = alerts.Check([Zoom, Mic], now.AddSeconds(2))!;
        Assert.Equal(("Discord", "Mikrofonu kullanıyor"), (notice.Title, notice.Text));
        Assert.Null(alerts.Check([Mic], now.AddSeconds(4)));
        Assert.Null(alerts.Check([], now.AddSeconds(6)));
        Assert.Null(alerts.Check([Mic], now.AddSeconds(20))); // Kısa ara.
        Assert.Equal("Kamerayı kullanıyor", alerts.Check([Mic with { Uses = SensorUse.Microphone | SensorUse.Camera }], now.AddSeconds(22))!.Text);
        Assert.NotNull(alerts.Check([Mic], now.AddMinutes(2)));
    }

    [Fact]
    public void Muted_microphone_stays_visible_without_any_app()
    {
        var content = PrivacyContent.Build([], muted: true)!;
        Assert.Equal(SensorUse.Muted, content.Sensors);
        Assert.Contains(content.Actions!, a => a.Id == PrivacyContent.UnmuteAction);
        Assert.DoesNotContain(PrivacyContent.Build([Zoom])!.Actions!, a => a.Id == PrivacyContent.MuteAction); // Kamera susturulamaz.
        Assert.Contains(PrivacyContent.Build([Mic])!.Actions!, a => a.Id == PrivacyContent.MuteAction);
    }

    [Fact]
    public void Unmute_opens_only_what_the_island_muted()
    {
        var mute = new MicMute([], []);
        Assert.Equal(["a", "c"], mute.Set(true, [new("a", false, Default: true), new("b", true), new("c", false)]).Keys);
        // "c" çıkarılmış: takılınca açılır.
        Assert.Equal(new Dictionary<string, bool> { ["a"] = false }, mute.Set(false, [new("a", true, Default: true), new("b", true)]));
        Assert.Equal(new Dictionary<string, bool> { ["c"] = false }, mute.Step([new("a", false, Default: true), new("b", true), new("c", true)]));
        Assert.Empty(mute.Step([new("a", false, Default: true), new("b", true), new("c", false)]));
    }

    [Fact]
    public void Plugged_in_microphone_is_muted_too()
    {
        var mute = new MicMute(["a"], []);
        Assert.Equal(new Dictionary<string, bool> { ["yeni"] = true }, mute.Step([new("a", true, Default: true), new("yeni", false)]));
        Assert.Empty(mute.Step([new("a", true, Default: true), new("yeni", true)]));
    }

    [Fact]
    public void Unmuting_in_windows_opens_the_rest()
    {
        var mute = new MicMute(["a", "b"], []);
        Assert.Equal(new Dictionary<string, bool> { ["b"] = false }, mute.Step([new("a", false, Default: true), new("b", true)]));
        Assert.Empty(mute.Held);
    }

    [Fact]
    public void Nobody_using_means_no_page() => Assert.Null(PrivacyContent.Build(PrivacyContent.Merge([])));

    [Fact]
    public void Dot_follows_the_use_without_taking_the_pill()
    {
        var m = new IslandStateMachine(new ContentOrder([]), idle: Clock);
        m.Publish(Clock, new("now", "14:32"));
        Assert.Equal(SensorUse.None, m.Current.Sensors);
        m.Publish(PrivacyContent.Page, PrivacyContent.Build([Mic])!);
        Assert.Equal(SensorUse.Microphone, m.Current.Sensors);
        Assert.Equal((IslandMode.Closed, Clock), (m.Current.Mode, m.Current.Main!.Key));
        m.Remove(PrivacyContent.Page);
        Assert.Equal(SensorUse.None, m.Current.Sensors);
    }

    [Fact]
    public void Dot_stays_even_if_the_page_is_hidden()
    {
        var m = new IslandStateMachine(new ContentOrder([]), idle: Clock, choices: new PageChoices([PrivacyContent.Page], [PrivacyContent.Page]));
        m.Publish(Clock, new("now", "14:32"));
        m.Publish(PrivacyContent.Page, PrivacyContent.Build([Zoom])!);
        Assert.Equal(SensorUse.Camera, m.Current.Sensors);
    }

    [Fact]
    public void Uninstalling_unmutes_only_what_the_island_muted()
    {
        var mute = new MicMute(["ours"], ["late"]);
        var changes = mute.Release([new("ours", true), new("late", true), new("theirs", true, Default: true), new("open", false)]);
        Assert.Equal(["late", "ours"], changes.Keys.Order());
        Assert.DoesNotContain(true, changes.Values);
        Assert.Empty(mute.Held);
    }
}
