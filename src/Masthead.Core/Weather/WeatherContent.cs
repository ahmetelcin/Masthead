using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Weather;

/// <summary>Hava durumu sayfası ve kapalı adadaki sıcaklık.</summary>
public static class WeatherContent
{
    public const string ModuleId = "weather", ContentId = "now", CityAction = "city";
    public const int HourCount = 8, DayCount = 5;


    public static ContentKey Page { get; } = new(ModuleId, ContentId);

    /// <summary>Şehir seçilmemişken veya hava alınamamışken.</summary>
    /// <param name="choose">Şehrin yazıldığı ayarı açan düğme görünsün.</param>
    public static IslandContent Empty(string reason, bool choose) => new(ContentId, Texts.Get("page.weather"), reason, new IslandIcon("\uE753"), PanelOnly: true,
        Actions: choose ? [new(CityAction, Texts.Get("weather.enterCity"))] : null) { Setup = choose };

    public static IslandContent Build(WeatherPlace place, WeatherReport report, DateTimeOffset now)
    {
        var local = now.ToOffset(report.Offset);
        var today = DateOnly.FromDateTime(local.DateTime);
        var icon = Icon(report.Code, report.IsDay);
        var hours = report.Hours.Where(h => h.At > now).Take(HourCount)
            .Select((h, i) => new IslandRow($"h{i}", h.At.ToString("HH:mm", CultureInfo.InvariantCulture), Degrees(h.Degrees), Icon: Icon(h.Code, h.IsDay)));
        var days = report.Days.Where(d => d.Date >= today).Take(DayCount)
            .Select((d, i) => new IslandRow($"d{i}", d.Date == today ? Texts.Get("date.today") : d.Date.ToString("dddd", Language.Culture), $"{Degrees(d.High)} / {Degrees(d.Low)}", Icon: Icon(d.Code, true), Note: Name(d.Code)));
        return new IslandContent(ContentId, Degrees(report.Degrees), Name(report.Code), icon, PanelOnly: true, Layout: IslandLayout.Weather,
            Facts: [new(ClosedSlot.Weather, Degrees(report.Degrees), icon)])
        {
            Weather = new IslandWeather(place.Name, Texts.Format("weather.feels", ("degrees", Degrees(report.Feels))), [.. hours], [.. days]),
        };
    }

    /// <summary>-0° yazılmaz.</summary>
    private static string Degrees(double value) => ((int)Math.Round(value, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture).Replace('-', '−') + "°";

    public static string Name(int code) => code switch
    {
        0 => Texts.Get("weather.clear"),
        1 => Texts.Get("weather.mostlyClear"),
        2 => Texts.Get("weather.partlyCloudy"),
        3 => Texts.Get("weather.cloudy"),
        45 or 48 => Texts.Get("weather.fog"),
        51 or 53 or 55 => Texts.Get("weather.drizzle"),
        56 or 57 or 66 or 67 => Texts.Get("weather.freezingRain"),
        61 => Texts.Get("weather.lightRain"),
        63 => Texts.Get("weather.rain"),
        65 => Texts.Get("weather.heavyRain"),
        71 => Texts.Get("weather.lightSnow"),
        73 or 77 => Texts.Get("weather.snow"),
        75 => Texts.Get("weather.heavySnow"),
        80 or 81 or 82 => Texts.Get("weather.showers"),
        85 or 86 => Texts.Get("weather.snowShowers"),
        95 or 96 or 99 => Texts.Get("weather.thunder"),
        _ => Texts.Get("weather.unknown"),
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
