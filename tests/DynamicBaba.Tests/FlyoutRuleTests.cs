using DynamicBaba.Core.Display;

namespace DynamicBaba.Tests;

public class FlyoutRuleTests
{
    [Theory]
    [InlineData(843, 1018, 1077, 1080, 1, true)]
    [InlineData(0, 0, 293, 78, 1.25, true)]
    [InlineData(875, 1019, 1044, 1080, 1, false)] // Yazılı bir uyarı veya boş pencere.
    [InlineData(0, 0, 1920, 1080, 1, false)]
    public void Only_the_level_bar_is_replaced(int left, int top, int right, int bottom, double scale, bool expected) =>
        Assert.Equal(expected, FlyoutRule.IsLevel(new(left, top, right, bottom), scale));
}
