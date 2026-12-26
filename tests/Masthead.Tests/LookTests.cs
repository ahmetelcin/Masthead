using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.Tests;

public class LookTests
{
    private static readonly CoverColor Cover = new(20, 0.5);

    [Fact]
    public void Song_color_wins_only_when_wanted_and_present()
    {
        var look = new IslandLook("ocean");
        var ocean = ThemeColors.All.Single(t => t.Id == "ocean").Tint;
        Assert.Equal(Cover.Tint, look.Tint(Cover));
        Assert.Equal(ocean, look.Tint(null));
        Assert.Equal(ocean, (look with { SongColor = false }).Tint(Cover));
        Assert.Equal(ThemeColors.All[0].Tint, new IslandLook("yok").Tint(null));
    }

    [Fact]
    public void Transparency_and_corners_do_not_depend_on_the_color()
    {
        var look = new IslandLook { Opacity = IslandOpacity.Clear, Corners = IslandCorners.Sharp };
        foreach (var other in new[] { look with { Theme = "rose" }, look with { SongColor = false } })
            Assert.Equal((look.Alpha, look.Radius), (other.Alpha, other.Radius));
        Assert.True(look.Alpha < 1);
        Assert.Equal((1, 26), (new IslandLook().Alpha, new IslandLook().Radius));
    }

    [Fact]
    public void Surfaces_stay_dark_enough_for_white_text() =>
        Assert.All(ThemeColors.All, t => Assert.True(Math.Max(t.Tint.Surface.R, Math.Max(t.Tint.Surface.G, t.Tint.Surface.B)) < 64));

    [Fact]
    public void Look_is_saved()
    {
        var look = new IslandLook("violet") { SongColor = false, Opacity = IslandOpacity.Light, Corners = IslandCorners.Medium };
        Assert.Equal(look, IslandSettings.Parse((IslandSettings.Empty with { Look = look }).Serialize())!.Look);
        Assert.Equal(new IslandLook(), IslandSettings.Parse("{}")!.Look);
        Assert.Equal(new IslandLook(), IslandSettings.Parse("""{"theme":"yok","opacity":"9","corners":"x"}""")!.Look);
    }
}
