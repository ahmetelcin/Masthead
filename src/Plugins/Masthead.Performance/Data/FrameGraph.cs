namespace Masthead.Performance;

/// <summary>Kare sürelerini grafiğin 0 ile 1 arası yüksekliklerine çevirir.</summary>
public static class FrameGraph
{
    public const int Frames = 240;

    /// <summary>
    /// Olağan kare hep aynı yükseklikte dursun diye ölçek ortanca süreye göredir: düz çizgi akıcı, yukarı çıkan yer takılmadır.
    /// Bu kadar katı ve üstü tepeye değer.
    /// </summary>
    private const float Top = 4;

    /// <summary>Çok yüksek FPS'de milisaniyenin altındaki oynamalar takılma gibi görünmesin.</summary>
    private const float LeastTop = 16;

    /// <returns><see cref="Frames"/> nokta, eskiden yeniye; çizilecek kadar kare yoksa boş.</returns>
    public static double[] Points(IReadOnlyList<float> times)
    {
        if (times.Count < 2)
            return [];
        float median = times.Order().ElementAt(times.Count / 2);
        float top = Math.Max(median * Top, LeastTop);
        // Nokta sayısı değişirse çizgi akmak yerine esner; oyunun ilk anlarında başı olağan kareyle doldurulur.
        return [.. Enumerable.Repeat(median, Math.Max(Frames - times.Count, 0)).Concat(times.TakeLast(Frames)).Select(t => (double)Math.Clamp(t / top, 0, 1))];
    }
}
