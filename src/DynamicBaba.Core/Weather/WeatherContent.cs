using System.Globalization;
using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.Weather;

/// <summary>Hava durumu sayfası ve kapalı adadaki sıcaklık.</summary>
public static class WeatherContent
{
    public const string ModuleId = "weather", ContentId = "now";
    public const int HourCount = 8, DayCount = 5;

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static ContentKey Page { get; } = new(ModuleId, ContentId);

    /// <summary>Şehir seçilmemişken veya hava alınamamışken.</summary>
    public static IslandContent Empty(string reason) => new(ContentId, "Hava durumu", reason, new IslandIcon("\uE753"), PanelOnly: true);

    public static IslandContent Build(WeatherPlace place, WeatherReport report, DateTimeOffset now)
    {
        var local = now.ToOffset(report.Offset);
        var today = DateOnly.FromDateTime(local.DateTime);
        var icon = Icon(report.Code, report.IsDay);
        var hours = report.Hours.Where(h => h.At > now).Take(HourCount)
            .Select((h, i) => new IslandRow($"h{i}", h.At.ToString("HH:mm", CultureInfo.InvariantCulture), Degrees(h.Degrees), Icon: Icon(h.Code, h.IsDay)));
        var days = report.Days.Where(d => d.Date >= today).Take(DayCount)
            .Select((d, i) => new IslandRow($"d{i}", d.Date == today ? "Bugün" : d.Date.ToString("dddd", Turkish), $"{Degrees(d.High)} / {Degrees(d.Low)}", Icon: Icon(d.Code, true), Note: Name(d.Code)));
        return new IslandContent(ContentId, Degrees(report.Degrees), Name(report.Code), icon, PanelOnly: true, Layout: IslandLayout.Weather,
            Facts: [new(ClosedSlot.Weather, Degrees(report.Degrees), icon)])
        {
            Weather = new IslandWeather(place.Name, $"Hissedilen {Degrees(report.Feels)}", [.. hours], [.. days]),
        };
    }

    /// <summary>-0° yazılmaz.</summary>
    private static string Degrees(double value) => ((int)Math.Round(value, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture).Replace('-', '−') + "°";

    public static string Name(int code) => code switch
    {
        0 => "Açık",
        1 => "Az bulutlu",
        2 => "Parçalı bulutlu",
        3 => "Bulutlu",
        45 or 48 => "Sisli",
        51 or 53 or 55 => "Çisenti",
        56 or 57 or 66 or 67 => "Dondurucu yağmur",
        61 => "Hafif yağmur",
        63 => "Yağmurlu",
        65 => "Kuvvetli yağmur",
        71 => "Hafif kar",
        73 or 77 => "Karlı",
        75 => "Yoğun kar",
        80 or 81 or 82 => "Sağanak yağış",
        85 or 86 => "Kar sağanağı",
        95 or 96 or 99 => "Gök gürültülü",
        _ => "Bilinmiyor",
    };

    /// <summary>Simge yazı tipinde kar tanesi yok; karın yerini soğuk termometre tutar.</summary>
    private static IslandIcon Icon(int code, bool day) => new(code switch
    {
        0 or 1 => day ? "\uE706" : "\uE708",
        >= 51 and <= 67 or >= 80 and <= 82 => "\uEB42",
        >= 71 and <= 77 or 85 or 86 => "\uE9CA",
        >= 95 => "\uE945",
        _ => "\uE753",
    });
}
