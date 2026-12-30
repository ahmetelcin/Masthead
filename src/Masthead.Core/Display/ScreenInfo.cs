namespace Masthead.Core.Display;

/// <param name="Id">Ekran takılıp çıkarılsa da değişmeyen kimlik.</param>
/// <param name="Number">Windows'un verdiği ekran numarası.</param>
/// <param name="Handle">Windows'taki tanıtıcısı; ekranlar değişince geçersiz olur.</param>
/// <param name="Scale">1 = 96 DPI.</param>
public sealed record ScreenInfo(string Id, int Number, nint Handle, PixelRect Bounds, double Scale, bool IsPrimary)
{
    /// <summary>Görev çubuğunun dışında kalan yer; bilinmiyorsa <c>null</c>.</summary>
    public PixelRect? Work { get; init; }
}
