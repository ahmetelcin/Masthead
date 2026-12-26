namespace DynamicBaba.App.Island;

/// <summary>Adanın ölçüleri (DIP). Pencere, haplar ve gölgeleri sığacak kadar büyüktür.</summary>
public sealed record IslandTheme
{
    public double WindowWidth { get; init; } = 860;
    public double WindowHeight { get; init; } = 400;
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
    /// <summary>Büyük menünün sayfaları: daha çok bilgi gösterir, boyları içeriklerine göredir.</summary>
    public bool Wide { get; init; }
    public double MenuWidth { get; init; } = 512;
    public double MenuPadding { get; init; } = 12;
    /// <summary>İkinci menü ile ada arası.</summary>
    public double SideGap { get; init; } = 7;
    /// <summary>Sözler: altta geniş ve alçak, yanda dar ve panelle aynı boyda.</summary>
    public double LyricsHeight { get; init; } = 88;
    public double LyricsSideWidth { get; init; } = 230;
    public double LyricPillHeight { get; init; } = 28;
    public double LyricPillWidth { get; init; } = 330;
    public double LyricPillSideWidth { get; init; } = 190;
    public double MaxTextWidth { get; init; } = 215;
    public double MaxRadius { get; init; } = 26;
}
