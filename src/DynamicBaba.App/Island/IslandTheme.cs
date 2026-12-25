namespace DynamicBaba.App.Island;

/// <summary>Adanın ölçüleri (DIP). Pencere, haplar ve gölgeleri sığacak kadar büyüktür.</summary>
public sealed record IslandTheme
{
    public double WindowWidth { get; init; } = 480;
    public double WindowHeight { get; init; } = 240;
    public double TopMargin { get; init; } = 8;
    public double PillGap { get; init; } = 10;
    public double ClosedHeight { get; init; } = 38;
    /// <summary>Kapalı haptaki yuvarlak kapak.</summary>
    public double ClosedCover { get; init; } = 28;
    /// <summary>Bütün sayfalar aynı boydadır; sayfa değişince ada zıplamaz.</summary>
    public double PanelWidth { get; init; } = 400;
    public double PanelHeight { get; init; } = 200;
    public double PageWidth { get; init; } = 330;
    public double PageHeight { get; init; } = 164;
    public double PagePadding { get; init; } = 18;
    public double MaxTextWidth { get; init; } = 250;
    public double MaxRadius { get; init; } = 40;
}
