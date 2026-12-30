using Masthead.Core.Content;

namespace Masthead.Tests;

public class TabStripTests
{
    [Fact]
    public void Everything_that_fits_stays_in_one_part()
    {
        Assert.Equal([new(0, 12)], TabStrip.Split(12, 12));
        Assert.Equal([new(0, 0)], TabStrip.Split(0, 12));
    }

    [Fact]
    public void Arrows_take_a_place_in_each_part() =>
        // Sağa ok; iki ok; iki ok; sola ok.
        Assert.Equal([new(0, 4), new(4, 7), new(7, 10), new(10, 14)], TabStrip.Split(14, 5));

    [Fact]
    public void Every_icon_is_in_exactly_one_part_and_no_part_is_too_long()
    {
        for (int slots = 1; slots <= 14; slots++)
        {
            for (int count = 0; count <= 60; count++)
            {
                var parts = TabStrip.Split(count, slots);
                Assert.Equal(Enumerable.Range(0, count), parts.SelectMany(p => Enumerable.Range(0, count).Take(p)));
                for (int i = 0; i < parts.Count; i++)
                {
                    int icons = parts[i].End.Value - parts[i].Start.Value, arrows = (i > 0 ? 1 : 0) + (i < parts.Count - 1 ? 1 : 0);
                    Assert.True(icons + arrows <= Math.Max(slots, 3) && (icons > 0 || count == 0), $"{count} {slots}");
                }
                Assert.All(Enumerable.Range(0, count), n => Assert.Contains(n, Enumerable.Range(0, count).Take(parts[TabStrip.Of(n, parts)])));
            }
        }
        Assert.Equal(0, TabStrip.Of(-1, TabStrip.Split(20, 5)));
    }
}
