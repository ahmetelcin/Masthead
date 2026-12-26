namespace Masthead.Core.Content;

public readonly record struct Rgb(byte R, byte G, byte B);

/// <summary>Şarkı kapağının baskın rengi; adanın zemini ve vurgusu bundan türetilir.</summary>
public readonly record struct CoverColor(double Hue, double Saturation)
{
    private const int Buckets = 24;
    /// <summary>Renkli piksellerin ortalama ağırlığı bunun altındaysa kapak siyah beyaz sayılır.</summary>
    private const double MinWeight = 0.03;

    /// <summary>Zeminin üstü. Beyaz yazı her renkte okunsun diye hep çok koyudur.</summary>
    public Rgb Surface => FromHsv(Hue, Math.Min(Saturation, 0.6), 0.23);

    /// <summary>Çubuk ve süre gibi küçük vurgular; koyu zeminde seçilecek kadar açıktır.</summary>
    public Rgb Accent => FromHsv(Hue, Math.Min(Saturation, 0.5), 1);

    public State.IslandTint Tint => new(Surface, Accent);

    /// <param name="bgra">Pikseller, dörder bayt.</param>
    /// <returns>Kapakta belirgin renk yoksa <c>null</c>.</returns>
    public static CoverColor? From(ReadOnlySpan<byte> bgra)
    {
        Span<double> weights = stackalloc double[Buckets], x = stackalloc double[Buckets], y = stackalloc double[Buckets], s = stackalloc double[Buckets];
        weights.Clear();
        x.Clear();
        y.Clear();
        s.Clear();
        double total = 0;
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            var (hue, saturation, value) = ToHsv(bgra[i + 2], bgra[i + 1], bgra[i]);
            double weight = saturation * saturation * value;
            int bucket = (int)(hue / 360 * Buckets) % Buckets;
            var (sin, cos) = Math.SinCos(hue * Math.PI / 180);
            weights[bucket] += weight;
            x[bucket] += cos * weight;
            y[bucket] += sin * weight;
            s[bucket] += saturation * weight;
            total += weight;
        }
        if (total <= MinWeight * (bgra.Length / 4))
            return null;

        // Bir renk iki dilimin sınırına düşebilir; komşusuyla birlikte bakılır.
        int best = 0;
        double most = -1;
        for (int i = 0; i < Buckets; i++)
        {
            double sum = weights[i] + weights[(i + 1) % Buckets];
            if (sum > most)
                (best, most) = (i, sum);
        }
        int next = (best + 1) % Buckets;
        double angle = Math.Atan2(y[best] + y[next], x[best] + x[next]) * 180 / Math.PI;
        return new CoverColor(angle < 0 ? angle + 360 : angle, (s[best] + s[next]) / most);
    }

    private static (double Hue, double Saturation, double Value) ToHsv(byte red, byte green, byte blue)
    {
        double r = red / 255.0, g = green / 255.0, b = blue / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), delta = max - Math.Min(r, Math.Min(g, b));
        if (delta == 0)
            return (0, 0, max);
        double hue = max == r ? (g - b) / delta : max == g ? 2 + (b - r) / delta : 4 + (r - g) / delta;
        return ((hue * 60 + 360) % 360, delta / max, max);
    }

    private static Rgb FromHsv(double hue, double saturation, double value)
    {
        byte Channel(double n)
        {
            double k = (n + hue / 60) % 6;
            return (byte)Math.Round(255 * (value - value * saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1)));
        }
        return new Rgb(Channel(5), Channel(3), Channel(1));
    }
}
