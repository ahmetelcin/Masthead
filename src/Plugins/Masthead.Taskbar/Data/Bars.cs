namespace Masthead.Taskbar;

/// <summary>Çubuğun rengi: yeşil, sarı veya kırmızı.</summary>
public enum BarState
{
    Normal,
    Paused,
    Error,
    /// <summary>Duraklatma veya hata; Windows'un bu dildeki adı tanınmıyor.</summary>
    Stopped,
}

/// <summary>Görev çubuğunda o an görülen bir çubuk.</summary>
/// <param name="Value">0 ile 1 arası, 1 dolu; süresi belirsizse <c>null</c>.</param>
/// <param name="StateName">Windows'un durum için kendi dilindeki sözcüğü.</param>
public sealed record BarReading(string Key, double? Value, BarState State = BarState.Normal, string? StateName = null);

public static class BarStates
{
    /// <summary>
    /// Windows durumu yalnızca çubuğun erişilebilirlik adında, arayüz diliyle verir. Türkçe adlar denendi,
    /// İngilizceler WinUI'nin metinleridir.
    /// </summary>
    public static BarState Parse(string? name) => name switch
    {
        null or "" => BarState.Normal,
        "Paused" or "Duraklat\u0131ld\u0131" => BarState.Paused,
        "Error" or "Hata" => BarState.Error,
        _ => BarState.Stopped,
    };

    /// <summary>Değer tek duyarlıklı sayıdan gelir: %40, 0.3999908 görünür.</summary>
    public static double Fraction(double value, double max) => value >= max ? 1 : value > 0 ? Math.Min(Math.Round(value / max, 4), 0.9999) : 0;
}
