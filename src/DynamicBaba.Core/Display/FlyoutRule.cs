namespace DynamicBaba.Core.Display;

/// <summary>Windows ses, parlaklık, uçak modu gibi uyarıları aynı pencerede gösterir; içeriği okunamaz.</summary>
public static class FlyoutRule
{
    // Çubuklu göstergenin gölgesiyle birlikte boyutu; düzey değişse de aynı kalır (ölçüldü).
    private const double LevelWidth = 234, LevelHeight = 62, Tolerance = 4;

    /// <summary>Ses veya parlaklık çubuğu mu? Boyutu tutmayan uyarıların yerini ada tutamaz.</summary>
    /// <param name="scale">Pencerenin ölçeği; %125 için 1,25.</param>
    public static bool IsLevel(PixelRect window, double scale) =>
        Math.Abs(window.Width / scale - LevelWidth) <= Tolerance && Math.Abs(window.Height / scale - LevelHeight) <= Tolerance;
}
