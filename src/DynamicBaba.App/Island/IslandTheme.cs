namespace DynamicBaba.App.Island;

/// <summary>Adanın ölçüleri (DIP). Pencere, haplar ve gölgeleri sığacak kadar büyüktür.</summary>
public sealed record IslandTheme
{
    public double WindowWidth { get; init; } = 440;
    public double WindowHeight { get; init; } = 164;
    public double TopMargin { get; init; } = 8;
    public double PillGap { get; init; } = 10;
    public double ClosedHeight { get; init; } = 32;
    /// <summary>Kapalı haptaki yuvarlak kapak.</summary>
    public double ClosedCover { get; init; } = 24;
    /// <summary>Bütün sayfalar aynı boydadır; sayfa değişince ada zıplamaz.</summary>
    public double PanelWidth { get; init; } = 340;
    public double PanelHeight { get; init; } = 124;
    public double PageWidth { get; init; } = 290;
    public double PageHeight { get; init; } = 98;
    public double PagePadding { get; init; } = 17;
    public double MaxTextWidth { get; init; } = 215;
    public double MaxRadius { get; init; } = 26;
}
