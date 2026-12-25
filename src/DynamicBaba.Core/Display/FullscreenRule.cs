namespace DynamicBaba.Core.Display;

public readonly record struct WindowFacts(PixelRect Bounds, bool IsMaximized, bool HasCaption, bool HasSizingFrame);

public static class FullscreenRule
{
    /// <summary>
    /// Görev çubuğu otomatik gizliyken büyütülmüş pencere de ekranı tamamen kaplar, bu yüzden
    /// boyut tek başına yetmez. Kendi başlığını çizen uygulamalar (Electron, Chrome) büyütülünce
    /// boyutlandırma çerçevesini korur; gerçek tam ekrana geçince çerçeveyi bırakır.
    /// </summary>
    public static bool IsFullscreen(WindowFacts window, PixelRect monitor) =>
        window.Bounds.Contains(monitor)
        && !(window.IsMaximized && (window.HasCaption || window.HasSizingFrame));
}
