using DynamicBaba.Core.Indicators;

namespace DynamicBaba.Tests;

public class IndicatorTests
{
    [Fact]
    public void First_reading_is_silent()
    {
        Assert.Empty(IndicatorContent.Locks(null, new(true, true)));
        Assert.Null(IndicatorContent.Brightness(null, 80));
    }

    [Fact]
    public void Only_the_changed_key_is_announced()
    {
        var caps = Assert.Single(IndicatorContent.Locks(new(false, true), new(true, true)));
        Assert.Equal(("Caps Lock", "Açık"), (caps.Title, caps.Text));
        var num = Assert.Single(IndicatorContent.Locks(new(true, true), new(true, false)));
        Assert.Equal(("Num Lock", "Kapalı"), (num.Title, num.Text));
    }

    [Fact]
    public void Brightness_shows_a_bar_when_it_changes()
    {
        Assert.Null(IndicatorContent.Brightness(80, 80));
        var notice = IndicatorContent.Brightness(80, 70)!;
        Assert.Equal(("%70", 0.7), (notice.Title, notice.Progress));
    }
}
