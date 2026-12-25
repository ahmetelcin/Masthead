namespace DynamicBaba.Core.Display;

/// <param name="IsClickThrough">Tıklamayı alttaki pencereye geçiren katman.</param>
public readonly record struct WindowFacts(
    PixelRect Bounds, bool IsMaximized, bool HasCaption, bool HasSizingFrame, bool IsClickThrough = false);

public static class FullscreenRule
{
    /// <summary>Tam ekran pencere monitörden en çok bu kadar taşar (gölge ve çerçeve payı).</summary>
    private const int MaxOverhang = 32;

    /// <summary>
    /// Görev çubuğu otomatik gizliyken büyütülmüş pencere de ekranı tamamen kaplar, bu yüzden
    /// boyut tek başına yetmez. Kendi başlığını çizen uygulamalar (Electron, Chrome) büyütülünce
    /// boyutlandırma çerçevesini korur; gerçek tam ekrana geçince çerçeveyi bırakır.
    /// Öteki monitöre de yayılan veya tıklamayı geçiren pencereler ekran görüntüsü aracı gibi
    /// katmanlardır, tam ekran sayılmaz.
    /// </summary>
    public static bool IsFullscreen(WindowFacts window, PixelRect monitor) =>
        !window.IsClickThrough
        && window.Bounds.Contains(monitor)
        && window.Bounds.Width <= monitor.Width + 2 * MaxOverhang
        && window.Bounds.Height <= monitor.Height + 2 * MaxOverhang
        && !(window.IsMaximized && (window.HasCaption || window.HasSizingFrame));
}
