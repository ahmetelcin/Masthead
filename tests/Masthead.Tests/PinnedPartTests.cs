using Masthead.Core.Layout;

namespace Masthead.Tests;

public class PinnedPartTests
{
    private static readonly PinnedPart Part = new(45, 262, 190);

    [Theory]
    [InlineData(0, 0, 262)]
    [InlineData(45, 0, 262)]
    [InlineData(80, 35, 227)]
    [InlineData(117, 72, 190)]
    [InlineData(400, 355, 190)]
    public void Stays_at_the_edge_and_shrinks(double offset, double shift, double height) => Assert.Equal((shift, height), Part.At(offset));

    [Fact]
    public void What_follows_it_is_only_covered_once_it_is_small()
    {
        for (double offset = 0; offset <= 117; offset++)
        {
            var (shift, height) = Part.At(offset);
            Assert.True(Part.Top + shift + height <= Part.Top + Part.Full + 0.001);
        }
    }

    [Fact]
    public void Focused_item_comes_out_from_behind_it()
    {
        Assert.Null(Part.Reveal(0, 315, 4));
        Assert.Null(Part.Reveal(400, 600, 4));
        double offset = Assert.NotNull(Part.Reveal(400, 500, 4));
        var (shift, height) = Part.At(offset);
        Assert.Equal(496, Part.Top + shift + height, 3);
        Assert.Equal(121, Part.Reveal(400, 315, 4));
    }
}
