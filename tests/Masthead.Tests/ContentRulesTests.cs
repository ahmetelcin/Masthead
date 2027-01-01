using System.Text.Json;
using Masthead.Core.Content;

namespace Masthead.Tests;

public class ContentRulesTests
{
    private static byte[] Png(int width, int height)
    {
        var b = new byte[32];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(b, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), height);
        return b;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Rejects_missing_id(string? id) => Assert.Null(ContentRules.Normalize(new(id!, "x")));

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(2, 1)]
    [InlineData(0.5, 0.5)]
    public void Clamps_progress(double given, double expected) =>
        Assert.Equal(expected, ContentRules.Normalize(new("a", "x", Progress: given))!.Progress);

    [Theory]
    [InlineData(1e-9, 0)]
    [InlineData(0.5, 0.5)]
    [InlineData(99, 16)]
    [InlineData(-1, 0)]
    public void Keeps_the_rate_playable(double given, double expected) => Assert.Equal(expected,
        ContentRules.Normalize(new("a", "x", Timeline: new(TimeSpan.FromSeconds(9), TimeSpan.Zero) { Rate = given }))!.Timeline!.Rate);

    [Fact]
    public void Drops_nan_progress() => Assert.Null(ContentRules.Normalize(new("a", "x", Progress: double.NaN))!.Progress);

    [Fact]
    public void Clips_text_and_tolerates_nulls_from_json()
    {
        var c = ContentRules.Normalize(new("a", null!, new string('x', 5000), Actions: [null!, new("b", null!)]))!;
        Assert.Equal("", c.Title);
        Assert.Equal(ContentRules.MaxText, c.Text!.Length);
        Assert.Equal("b", Assert.Single(c.Actions!).Label);
    }

    [Fact]
    public void Limits_actions() => Assert.Equal(ContentRules.MaxActions, ContentRules.Normalize(
        new("a", "x", Actions: Enumerable.Range(0, 9).Select(i => new IslandAction($"{i}", "l")).ToList()))!.Actions!.Count);

    [Fact]
    public void Accepts_only_reasonable_png()
    {
        Assert.NotNull(ContentRules.Normalize(new("a", "x", Icon: new(Png: Png(64, 64))))!.Icon);
        Assert.Null(ContentRules.Normalize(new("a", "x", Icon: new(Png: Png(30000, 30000))))!.Icon);
        Assert.Null(ContentRules.Normalize(new("a", "x", Icon: new(Png: [1, 2, 3])))!.Icon);
    }

    [Fact]
    public void Cleans_sliders()
    {
        var c = ContentRules.Normalize(new("a", "x", Sliders:
            [null!, new("oyun", "Oyun", 3), new("oyun", "Yinelenen", 0), new("bozuk", "x", double.NaN), new("mik", null!, -1)]))!;
        Assert.Equal([new("oyun", "Oyun", 1), new("mik", "mik", 0)], c.Sliders!);
    }

    [Fact]
    public void Cleans_timeline()
    {
        static IslandTimeline? Clean(IslandTimeline t) => ContentRules.Normalize(new("a", "x", Timeline: t))!.Timeline;
        var minute = TimeSpan.FromMinutes(1);
        Assert.Null(Clean(new(TimeSpan.Zero, TimeSpan.Zero)));
        Assert.Equal(new(minute, minute, 0), Clean(new(minute, TimeSpan.FromHours(1), double.NaN)));
        Assert.Equal(new(minute, TimeSpan.Zero, 0), Clean(new(minute, -minute, -2)));
    }

    [Fact]
    public void Survives_json_round_trip()
    {
        var c = new IslandContent("a", "Başlık", "metin", new("\uE768", [1, 2]), 0.4, [new("dur", "Durdur", Selected: true)],
            new(TimeSpan.FromMinutes(3), TimeSpan.FromSeconds(5), CanSeek: true), [new("ses", "Ses", 0.5)]);
        string json = JsonSerializer.Serialize(c);
        Assert.Equal(json, JsonSerializer.Serialize(JsonSerializer.Deserialize<IslandContent>(json)));
    }

    [Fact]
    public void Graph_keeps_the_newest_points_in_range()
    {
        double[]? Graph(params double[] points) =>
            ContentRules.NormalizeOverlay(new("o", [new IslandRow("r", "a", "b") { Graph = points }]))!.Rows[0].Graph?.ToArray();
        Assert.Equal([0, 1, 0, 0, 0.5], Graph(-3, 7, double.NaN, double.PositiveInfinity, 0.5)!);
        Assert.Null(Graph(0.5));
        Assert.Null(Graph());
        var many = Graph([.. Enumerable.Range(0, 300).Select(i => i / 300.0)])!;
        Assert.Equal((ContentRules.MaxGraphPoints, 0.2, 299 / 300.0), (many.Length, many[0], many[^1]));
    }
}
