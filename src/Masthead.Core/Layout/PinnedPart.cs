namespace Masthead.Core.Layout;

/// <summary>Sayfa kaydırılırken üstte kalan bölüm: kenara değince durur, küçülür, sonra altındakiler arkasından geçer.</summary>
/// <param name="Top">Kaydırılmamışken sayfanın başına uzaklığı.</param>
/// <param name="Full">Kaydırılmamış yüksekliği.</param>
/// <param name="Small">En küçük yüksekliği.</param>
public readonly record struct PinnedPart(double Top, double Full, double Small)
{
    /// <returns>Kendi yerinden ne kadar aşağıda duracağı ve yüksekliği.</returns>
    public (double Shift, double Height) At(double offset)
    {
        double shift = Math.Max(0, offset - Top);
        return (shift, Math.Max(Math.Min(Small, Full), Full - shift));
    }

    /// <summary>Klavyeyle gelinen kutu üstte kalanın arkasında kalmasın.</summary>
    /// <param name="itemTop">Kutunun sayfanın başına uzaklığı.</param>
    /// <returns>Yeni kaydırma; kutu zaten görünüyorsa <c>null</c>.</returns>
    public double? Reveal(double offset, double itemTop, double gap)
    {
        var (shift, height) = At(offset);
        if (itemTop - gap >= Top + shift + height)
            return null;
        // Bölüm kenardayken altı, kaydırmanın Small kadar aşağısındadır.
        return Math.Max(0, itemTop - gap - Math.Min(Small, Full));
    }
}
