namespace Masthead.Core.Display;

/// <param name="IsClickThrough">Tıklamayı alttaki pencereye geçiren katman.</param>
/// <param name="IsGame">Windows'un oyun olarak tanıdığı program.</param>
public readonly record struct WindowFacts(
    PixelRect Bounds, bool IsMaximized, bool HasCaption, bool HasSizingFrame, bool IsClickThrough = false, bool IsGame = false);

public static class FullscreenRule
{
    /// <summary>Tam ekran pencere monitörden en çok bu kadar taşar (gölge ve çerçeve payı).</summary>
    private const int MaxOverhang = 32;

    /// <summary>Bazı oyunlar borderless kipte ekrandan bir iki piksel eksik açılır.</summary>
    private const int GameGap = 2;

    /// <summary>
    /// Görev çubuğu otomatik gizliyken büyütülmüş pencere de ekranı tamamen kaplar, bu yüzden
    /// boyut tek başına yetmez. Kendi başlığını çizen uygulamalar (Electron, Chrome) büyütülünce
    /// boyutlandırma çerçevesini korur; gerçek tam ekrana geçince çerçeveyi bırakır.
    /// Öteki monitöre de yayılan veya tıklamayı geçiren pencereler ekran görüntüsü aracı gibi
    /// katmanlardır, tam ekran sayılmaz. Çerçevesini koruyan borderless oyun ekrana tam oturur; ekranı dolduran
    /// sıradan pencerenin görünmez kenarları ise ekrandan taşar. Oyun olduğu bilinen programda çerçeveye bakılmaz.
    /// </summary>
    public static bool IsFullscreen(WindowFacts window, PixelRect monitor)
    {
        if (!Covers(window, monitor))
            return false;
        if (window.IsGame)
            return true;
        bool framed = window.HasCaption || window.HasSizingFrame;
        return window.Bounds.Contains(monitor) && !(framed && (window.IsMaximized || window.Bounds != monitor));
    }

    /// <summary>Pencere bu ekranı kaplıyor; tam ekran mı büyütülmüş mü olduğu ayrıca bakılır.</summary>
    public static bool Covers(WindowFacts window, PixelRect monitor) =>
        !window.IsClickThrough
        && new PixelRect(window.Bounds.Left - GameGap, window.Bounds.Top - GameGap, window.Bounds.Right + GameGap, window.Bounds.Bottom + GameGap).Contains(monitor)
        && window.Bounds.Width <= monitor.Width + 2 * MaxOverhang
        && window.Bounds.Height <= monitor.Height + 2 * MaxOverhang;
}
