using System.Globalization;

namespace Masthead.Sensor;

/// <summary>İşlemcinin ham yazmaçlarından sıcaklık. Yazmaçların anlamı Intel SDM'den ve Linux'un k10temp sürücüsünden bilinir.</summary>
internal static class CpuHeat
{
    public const string Intel = "IntelMSR", Amd = "AMDFamily17";

    /// <summary>Kapalı veya bozuk sensör sıfır ya da uç bir değer verir.</summary>
    public static bool IsReal(float celsius) => celsius is > 0 and < 126;

    /// <param name="identifier">Ör. "Intel64 Family 6 Model 151 Stepping 2".</param>
    /// <returns>Bu işlemciyi okuyan modül; desteklenmiyorsa <c>null</c>.</returns>
    public static string? Module(string? vendor, string? identifier)
    {
        string[] words = (identifier ?? "").Split(' ');
        int at = Array.IndexOf(words, "Family");
        if (at < 0 || at + 1 >= words.Length || !int.TryParse(words[at + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int family))
            return null;
        return vendor switch
        {
            "GenuineIntel" when family == 6 => Intel,
            "AuthenticAMD" when family is >= 0x17 and <= 0x1A => Amd,
            _ => null,
        };
    }

    /// <param name="status">Sıcaklık durumu; sınıra kalan derece.</param>
    /// <param name="target">Sınır (TjMax).</param>
    public static float? FromIntel(ulong status, ulong target)
    {
        int left = (int)(status >> 16 & 0x7F), limit = (int)(target >> 16 & 0xFF);
        // Bazı işlemciler geçerli bitini koymaz; o zaman sıfır, okunmamış demektir.
        bool valid = (status & 0x80000000) != 0 || left != 0;
        return valid && limit is > 50 and < 126 && IsReal(limit - left) ? limit - left : null;
    }

    /// <param name="name">İşlemcinin adı; ilk Ryzen'lerin bir kısmı fan hızlansın diye fazla gösterir.</param>
    public static float? FromAmd(uint raw, string? name)
    {
        float celsius = (raw >> 21) * 0.125f;
        if ((raw & 0x80000) != 0 || (raw & 0x30000) == 0x30000)
            celsius -= 49;
        name ??= "";
        if (Has("1600X") || Has("1700X") || Has("1800X"))
            celsius -= 20;
        else if (Has("2700X"))
            celsius -= 10;
        else if (Has("Threadripper 19") || Has("Threadripper 29"))
            celsius -= 27;
        return IsReal(celsius) ? celsius : null;

        bool Has(string model) => name.IndexOf(model, StringComparison.Ordinal) >= 0;
    }
}
