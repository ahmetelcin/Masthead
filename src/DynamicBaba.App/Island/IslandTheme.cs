namespace DynamicBaba.App.Island;

/// <summary>Adanın ölçüleri (DIP). Pencere, açık görünümün büyüyebileceği en geniş alandır.</summary>
public sealed record IslandTheme
{
    public double WindowWidth { get; init; } = 440;
    public double WindowHeight { get; init; } = 320;
    public double TopMargin { get; init; } = 8;
    public double PillGap { get; init; } = 8;
    public double ClosedHeight { get; init; } = 32;
    public double ExpandedWidth { get; init; } = 340;
    public double MaxTextWidth { get; init; } = 260;
}
