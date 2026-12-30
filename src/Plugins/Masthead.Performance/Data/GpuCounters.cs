using System.Globalization;
using System.Text.RegularExpressions;

namespace Masthead.Performance;

/// <summary>Windows'un ekran kartı sayaçlarını karta göre toplar. Kartın kimliği (LUID) sayaç örneğinin adındadır.</summary>
public static partial class GpuCounters
{
    [GeneratedRegex("luid_0x([0-9a-f]{8})_0x([0-9a-f]{8})(?:_phys_\\d+)?(?:_eng_(\\d+))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Instance();

    /// <summary>
    /// Kartın yükü en çok çalışan biriminin yüküdür (Görev Yöneticisi gibi); birimin yükü programlarınkinin toplamıdır.
    /// </summary>
    public static Dictionary<long, float> Usage(IEnumerable<(string Name, double Value)> engines)
    {
        var busy = new Dictionary<(long, int), double>();
        foreach (var (name, value) in engines)
        {
            if (Parse(name) is ({ } gpu, { } engine))
                busy[(gpu, engine)] = busy.GetValueOrDefault((gpu, engine)) + value;
        }
        return busy.GroupBy(b => b.Key.Item1).ToDictionary(g => g.Key, g => (float)Math.Clamp(g.Max(b => b.Value), 0, 100));
    }

    /// <summary>Kullanılan ekran belleği (MB).</summary>
    public static Dictionary<long, float> Memory(IEnumerable<(string Name, double Value)> adapters)
    {
        var used = new Dictionary<long, float>();
        foreach (var (name, value) in adapters)
        {
            if (Parse(name).Gpu is { } gpu)
                used[gpu] = used.GetValueOrDefault(gpu) + (float)(value / (1024 * 1024));
        }
        return used;
    }

    private static (long? Gpu, int? Engine) Parse(string name)
    {
        var match = Instance().Match(name);
        if (!match.Success)
            return default;
        long high = long.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            low = long.Parse(match.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (high << 32 | low, int.TryParse(match.Groups[3].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int engine) ? engine : null);
    }
}
