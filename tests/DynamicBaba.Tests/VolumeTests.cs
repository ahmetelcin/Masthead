using DynamicBaba.Core.Audio;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;
using DynamicBaba.SteelSeries;

namespace DynamicBaba.Tests;

public class VolumeTests
{
    private const string SonarOutput = "SteelSeries Sonar - Gaming (SteelSeries Sonar Virtual Audio Device)";
    private static readonly VolumeState Speaker = new("Hoparlör", 0.98, false);
    private static readonly ContentKey Mixer = new("sonar", SonarContent.ContentId);

    private static SonarState Sonar(double master, SonarMode mode = SonarMode.Classic) =>
        new(mode, [new("master", master, false), new("game", master, false)], null, [], null);

    [Fact]
    public void Shows_the_windows_volume()
    {
        var c = VolumeContent.Build(Speaker);
        Assert.Equal(("Hoparlör", 0.98, false), (c.Text, c.Sliders![0].Value, c.Sliders[0].Action!.Selected));
    }

    [Fact]
    public void Notifies_level_mute_and_device_changes()
    {
        Assert.Null(VolumeContent.Notice(null, Speaker));
        Assert.Null(VolumeContent.Notice(Speaker, Speaker with { Level = 0.98000002 }));
        var level = VolumeContent.Notice(Speaker, Speaker with { Level = 0.5 })!;
        Assert.Equal((VolumeContent.ContentId, "%50", 0.5), (level.Id, level.Title, level.Progress));
        Assert.Equal("Sessiz", VolumeContent.Notice(Speaker, Speaker with { Muted = true })!.Title);
        var device = VolumeContent.Notice(Speaker, new("Kulaklık", 0.2, false))!;
        Assert.Equal(("device", "Kulaklık"), (device.Id, device.Text));
    }

    [Fact]
    public void Sonar_owns_the_volume_only_in_classic_mode_and_on_its_own_device()
    {
        Assert.True(SonarContent.OwnsVolume(Sonar(1), SonarOutput.ToUpperInvariant()));
        Assert.False(SonarContent.OwnsVolume(Sonar(1), "Hoparlör (Realtek(R) Audio)"));
        Assert.False(SonarContent.OwnsVolume(Sonar(1), null));
        Assert.False(SonarContent.OwnsVolume(Sonar(1, SonarMode.Streamer), SonarOutput));
        Assert.False(SonarContent.OwnsVolume(Sonar(1) with { Channels = [new("game", 1, false)] }, SonarOutput));
        Assert.Null(SonarContent.Build(Sonar(1)).Replaces);
        Assert.Null(SonarContent.Build(Sonar(1, SonarMode.Streamer), ownsVolume: true).Replaces);
        Assert.Equal(("%50", "Sonar ana ses"), (SonarContent.MasterNotice(Sonar(1).Channels, Sonar(0.5).Channels)!.Title, SonarContent.MasterNotice(Sonar(1).Channels, Sonar(0.5).Channels)!.Text));
        Assert.Null(SonarContent.MasterNotice(Sonar(1).Channels, Sonar(1).Channels));
    }

    [Fact]
    public void Windows_volume_returns_when_sonar_leaves()
    {
        ContentKey clock = new("clock", "now"), apps = new("apps", "apps"), windows = VolumeContent.Page;
        var m = new IslandStateMachine(new ContentOrder([]), idle: clock, layouts: new(new(ClosedSlot.Empty, ClosedSlot.Volume, ClosedSlot.Empty), ClosedLayouts.Default.Music));
        string? Level() => m.Current.Face!.Center?.Text;
        bool Notifies(ContentKey key)
        {
            m.Notify(new(key, new(key.ContentId, "%1"), TimeSpan.FromSeconds(1)), transient: true);
            bool shown = m.Current.Notification?.Key == key;
            m.NotificationExpired();
            return shown;
        }
        m.Publish(clock, new("now", "12:00"));
        m.Publish(windows, VolumeContent.Build(Speaker with { Level = 0.3 }));
        m.Publish(apps, new("apps", "Uygulamalar", PanelOnly: true, CompanionOf: windows));
        Assert.Equal(("%30", true), (Level(), Notifies(windows)));

        m.Publish(Mixer, SonarContent.Build(Sonar(0.8), ownsVolume: true));
        Assert.Equal(("%80", false), (Level(), Notifies(windows)));
        Assert.True(Notifies(new("volume", "device")));
        Assert.DoesNotContain(m.Current.Contents, c => c.Key == windows);
        m.TogglePinned();
        m.ScrollPage(m.Current.Contents.ToList().FindIndex(c => c.Key == Mixer) - m.Current.PageIndex);
        Assert.Equal((Mixer, apps), (m.Current.Page!.Key, m.Current.Companion!.Key));
        m.TogglePinned();
        Assert.Contains(IslandMenu.Home(m.Available), c => c.Entry.Key == Mixer);

        m.Publish(Mixer, SonarContent.Build(Sonar(0.8, SonarMode.Streamer))); // Yayıncı modu.
        Assert.Equal(("%30", true), (Level(), Notifies(windows)));
        m.Publish(Mixer, SonarContent.Build(Sonar(0.8), ownsVolume: true));
        m.RemoveModule("sonar"); // GG kapandı, eklenti çöktü veya kapatıldı.
        Assert.Equal(("%30", true), (Level(), Notifies(windows)));
        Assert.Contains(m.Current.Contents, c => c.Key == windows);
    }

    [Theory]
    [InlineData("sonar", "buds", false, "buds")]
    [InlineData("fx", "buds", false, "buds")]
    [InlineData("fx", "buds", true, null)] // FxSound çalışıyor: bilerek seçilmiş.
    [InlineData("sonar", "buds", true, "buds")]
    [InlineData("speaker", "buds", false, null)] // Zaten gerçek aygıt.
    [InlineData("sonar", "gone", false, "buds")]
    [InlineData("sonar", "fx", false, "buds")]
    [InlineData(null, "buds", false, null)]
    public void Sound_leaves_a_dead_virtual_output(string? current, string last, bool fxSoundRuns, string? expected)
    {
        AudioOutput[] outputs = [new("fx", "FxSound Speakers (FxSound Audio Enhancer)", 1), new("sonar", SonarOutput, 1),
            new("monitor", "MB169CK (HD Audio Driver for Display Audio)", 9), new("speaker", "Hoparlör (Realtek(R) Audio)", 1), new("buds", "Kulaklıklar (2- Arctis GameBuds)", 3)];
        Assert.Equal(expected, OutputChoice.Pick(outputs, current, last, fxSoundRuns)?.Id);
        Assert.Null(OutputChoice.Pick(outputs[..2], "sonar", last, false));
        Assert.Equal("speaker", OutputChoice.Pick(outputs[..4], "sonar", "buds", false)!.Id);
    }

    [Fact]
    public void Reads_the_real_output()
    {
        Assert.Equal("{0}.{b}", SonarJson.OutputDevice("""[{"id":"mic","deviceId":"m"},{"id":"game","deviceId":"{0}.{b}","isRunning":true}]"""));
        Assert.Null(SonarJson.OutputDevice("""[{"id":"game","deviceId":""}]"""));
        Assert.Null(SonarJson.OutputDevice("{}"));
    }

    [Fact]
    public void Reads_and_writes_sonar_master()
    {
        Assert.Equal(new SonarChannel("master", 0.9, true), SonarJson.Master("""{"masters":{"classic":{"volume":0.9,"muted":true}},"devices":{}}"""));
        Assert.Null(SonarJson.Master("{}"));
        Assert.Equal("volumeSettings/classic/master/Volume/0.90", SonarContent.SliderRequest("master", 0.9));
    }
}
