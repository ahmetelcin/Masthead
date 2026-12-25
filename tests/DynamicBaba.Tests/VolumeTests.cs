using DynamicBaba.Core.Audio;
using DynamicBaba.Core.Sonar;

namespace DynamicBaba.Tests;

public class VolumeTests
{
    private static readonly VolumeState Sonar = new("SteelSeries Sonar - Gaming (SteelSeries Sonar Virtual Audio Device)", 0.98, false, VolumeSource.Sonar);

    [Fact]
    public void Shows_what_the_volume_keys_change()
    {
        var c = VolumeContent.Build(Sonar);
        Assert.Equal(("Sonar ana ses", 0.98, false), (c.Text, c.Sliders![0].Value, c.Sliders[0].Action!.Selected));
        Assert.Equal("Hoparlör", VolumeContent.Build(Sonar with { Source = VolumeSource.Windows, Device = "Hoparlör" }).Text);
        Assert.True(VolumeContent.IsSonarDevice(Sonar.Device.ToUpperInvariant()));
        Assert.False(VolumeContent.IsSonarDevice("Hoparlör (Realtek(R) Audio)"));
    }

    [Fact]
    public void Notifies_level_mute_and_device_changes()
    {
        Assert.Null(VolumeContent.Notice(null, Sonar));
        Assert.Null(VolumeContent.Notice(Sonar, Sonar with { Level = 0.98000002 }));
        var level = VolumeContent.Notice(Sonar, Sonar with { Level = 0.5 })!;
        Assert.Equal(("level", "%50", 0.5), (level.Id, level.Title, level.Progress));
        Assert.Equal("Sessiz", VolumeContent.Notice(Sonar, Sonar with { Muted = true })!.Title);
        var device = VolumeContent.Notice(Sonar, new("Hoparlör", 0.2, false, VolumeSource.Windows))!;
        Assert.Equal(("device", "Hoparlör"), (device.Id, device.Text));
    }

    [Fact]
    public void Reads_and_writes_sonar_master()
    {
        Assert.Equal(new SonarChannel("master", 0.9, true), SonarJson.Master("""{"masters":{"classic":{"volume":0.9,"muted":true}},"devices":{}}"""));
        Assert.Null(SonarJson.Master("{}"));
        Assert.Equal("volumeSettings/classic/master/Volume/0.90", SonarContent.MasterVolumeRequest(0.9));
        Assert.Equal("volumeSettings/classic/master/Mute/true", SonarContent.MasterMuteRequest(true));
    }
}
