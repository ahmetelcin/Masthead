using DynamicBaba.Core.Asus;

namespace DynamicBaba.Tests;

public class AsusTests
{
    [Fact]
    public void Shows_mode_temperatures_and_fans()
    {
        var c = AsusContent.Build("Turbo", new(76, 51, false, 3600, 0), canSwitch: true)!;
        Assert.Equal(("Turbo", "Güç modu"), (c.Title, c.Text));
        Assert.Equal([("76 °C", "fan 3600 dev/dk"), ("51 °C", "fan duruyor")], c.Rows!.Select(r => (r.Text, r.Note)));
        Assert.Equal(AsusContent.NextModeAction, Assert.Single(c.Actions!).Id);
    }

    [Fact]
    public void Sleeping_gpu_is_named_and_unknown_values_are_left_out()
    {
        var c = AsusContent.Build("Dengeli", new(60, null, true, null, null), canSwitch: false)!;
        Assert.Equal(["60 °C", "uykuda"], c.Rows!.Select(r => r.Text));
        Assert.Null(c.Actions);
        Assert.Single(AsusContent.Build(null, new(60, null, false, null, null), false)!.Rows!);
        Assert.Null(AsusContent.Build(null, null, false));
    }

    [Fact]
    public void Changed_shortcut_is_noticed()
    {
        Assert.True(GHelperConfig.Parse("""{"performance_mode":0,"skip_hotkeys":1}""")!.HasDefaultShortcut);
        Assert.False(GHelperConfig.Parse("""{"keybind_profile":117}""")!.HasDefaultShortcut);
        Assert.False(GHelperConfig.Parse("""{"modifier_keybind":"win-shift"}""")!.HasDefaultShortcut);
    }
}
