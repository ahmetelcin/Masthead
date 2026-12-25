using DynamicBaba.Core.Display;

namespace DynamicBaba.Tests;

public class DisplayTests
{
    [Theory]
    [InlineData(new double[] { 100, 100, 100 }, 250, 2)]
    [InlineData(new double[] { 100, 100 }, 200, 2)]
    [InlineData(new double[] { 300, 10 }, 200, 1)]
    [InlineData(new double[] { }, 200, 0)]
    public void Shows_rows_that_fit(double[] heights, double available, int expected) =>
        Assert.Equal(expected, RowFit.Count(heights, available));

    private static readonly PixelRect Monitor = new(0, 0, 1920, 1080);

    [Theory]
    [InlineData(0, 0, 1920, 1080, 1.0)]
    [InlineData(0, 0, 2560, 1440, 1.25)]
    [InlineData(0, 0, 3840, 2160, 1.5)]
    [InlineData(-2560, -300, 0, 1140, 1.75)]
    [InlineData(1920, 914, 3840, 1994, 2.0)]
    [InlineData(0, 0, 1366, 768, 1.0)]
    [InlineData(-1080, 0, 0, 1920, 1.25)]
    public void Island_is_top_centered_at_every_scale(int l, int t, int r, int b, double scale)
    {
        var monitor = new PixelRect(l, t, r, b);
        var island = IslandPlacement.TopCenter(monitor, scale, 440, 320);
        Assert.Equal(monitor.Top, island.Top);
        Assert.Equal(440 * scale, island.Width, 0.5);
        Assert.Equal(320 * scale, island.Height, 0.5);
        Assert.InRange((island.Left - monitor.Left) - (monitor.Right - island.Right), -1, 1);
        Assert.True(monitor.Contains(island));
    }

    [Theory]
    // Büyütülmüş, görev çubuğu gizli: ada görünür kalır.
    [InlineData(-8, -8, 1928, 1088, true, true, true, false)]
    [InlineData(-8, -8, 1928, 1088, true, false, true, false)]
    [InlineData(0, 0, 1920, 1080, true, false, true, false)]
    // Görev çubuğunun açılabilmesi için bir piksel bırakan büyütülmüş pencere.
    [InlineData(0, 0, 1920, 1079, true, false, false, false)]
    // F11 ve kenarlıksız oyun: ada gizlenir.
    [InlineData(0, 0, 1920, 1080, false, false, false, true)]
    [InlineData(0, 0, 1920, 1080, true, false, false, true)]
    [InlineData(-1, -1, 1921, 1081, false, false, false, true)]
    // Sıradan pencere.
    [InlineData(100, 100, 900, 700, false, true, true, false)]
    public void Fullscreen_rule(int l, int t, int r, int b, bool maximized, bool caption, bool frame, bool expected) =>
        Assert.Equal(expected, FullscreenRule.IsFullscreen(new(new(l, t, r, b), maximized, caption, frame), Monitor));

    [Theory]
    [InlineData(0, 0, 3840, 1994)] // İki monitöre yayılan ekran görüntüsü katmanı.
    [InlineData(-1920, 0, 1920, 1080)]
    [InlineData(0, -1080, 1920, 1080)]
    public void Window_spanning_monitors_is_not_fullscreen(int l, int t, int r, int b) =>
        Assert.False(FullscreenRule.IsFullscreen(new(new(l, t, r, b), false, false, false), Monitor));

    [Fact]
    public void Click_through_overlay_is_not_fullscreen() =>
        Assert.False(FullscreenRule.IsFullscreen(new(Monitor, false, false, false, IsClickThrough: true), Monitor));
}
