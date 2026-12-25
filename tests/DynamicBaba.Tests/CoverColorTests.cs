using DynamicBaba.Core.Content;

namespace DynamicBaba.Tests;

public class CoverColorTests
{
    private static byte[] Pixels(params (byte R, byte G, byte B, int Count)[] parts) =>
        parts.SelectMany(p => Enumerable.Repeat(new byte[] { p.B, p.G, p.R, 255 }, p.Count).SelectMany(x => x)).ToArray();

    [Fact]
    public void Picks_the_dominant_color_not_the_average()
    {
        var color = CoverColor.From(Pixels((220, 40, 30, 60), (30, 60, 220, 30), (240, 240, 240, 50)))!.Value;
        Assert.InRange(color.Hue, 0, 10);
        Assert.True(color.Surface.R > color.Surface.G && color.Accent.R == 255);
    }

    [Fact]
    public void Red_on_both_sides_of_the_hue_circle_stays_red()
    {
        var color = CoverColor.From(Pixels((220, 20, 40, 50), (220, 40, 20, 50)))!.Value;
        Assert.True(color.Hue is > 350 or < 10);
    }

    [Theory]
    [InlineData(255, 255, 0)]
    [InlineData(0, 255, 255)]
    [InlineData(255, 0, 255)]
    public void Surface_is_always_dark_enough_for_white_text(byte r, byte g, byte b)
    {
        var s = CoverColor.From(Pixels((r, g, b, 10)))!.Value.Surface;
        Assert.True(Math.Max(s.R, Math.Max(s.G, s.B)) <= 60);
    }

    [Fact]
    public void Gray_or_empty_cover_has_no_color()
    {
        Assert.Null(CoverColor.From(Pixels((0, 0, 0, 10), (200, 200, 200, 90), (120, 122, 121, 40))));
        Assert.Null(CoverColor.From([]));
    }
}
