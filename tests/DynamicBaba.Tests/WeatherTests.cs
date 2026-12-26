using System.Text.Json;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Weather;

namespace DynamicBaba.Tests;

public class WeatherTests
{
    private const long Midnight = 1798232400; // 26 Aralık 2026 00:00, UTC+3
    private static readonly WeatherPlace Ankara = new("Ankara", "Türkiye", 39.92, 32.85);

    private static string Forecast(string temperature = "-0.4", int code = 3)
    {
        string Join(IEnumerable<object> values) => string.Join(',', values);
        var hours = Enumerable.Range(0, 48);
        return $$$"""
            {"utc_offset_seconds":10800,"current":{"time":1,"temperature_2m":{{{temperature}}},"apparent_temperature":-3.6,"weather_code":{{{code}}},"is_day":1},
            "hourly":{"time":[{{{Join(hours.Select(h => (object)(Midnight + h * 3600)))}}}],"temperature_2m":[{{{Join(hours.Select(h => (object)(h == 47 ? "null" : h)))}}}],"weather_code":[{{{Join(hours.Select(_ => (object)61))}}}],"is_day":[{{{Join(hours.Select(_ => (object)0))}}}]},
            "daily":{"time":[{{{Midnight}}},{{{Midnight + 86400}}}],"weather_code":[0,73],"temperature_2m_max":[10.5,2],"temperature_2m_min":[1.2,-4.5]}}
            """;
    }

    [Fact]
    public void Page_shows_now_the_next_hours_and_days()
    {
        var report = OpenMeteo.ReadForecast(Forecast());
        var c = ContentRules.Normalize(WeatherContent.Build(Ankara, report, DateTimeOffset.FromUnixTimeSeconds(Midnight + 22 * 3600 + 60)))!;
        Assert.Equal(("0°", "Bulutlu", "Hissedilen −4°"), (c.Title, c.Text, c.Weather!.Feels));
        Assert.Equal(["23:00 23°", "00:00 24°", "01:00 25°"], c.Weather.Hours.Take(3).Select(h => $"{h.Label} {h.Text}"));
        Assert.Equal(["Bugün 11° / 1° Açık", "Pazar 2° / −5° Karlı"], c.Weather.Days.Select(d => $"{d.Label} {d.Text} {d.Note}"));
        Assert.Equal((ClosedSlot.Weather, "0°"), (c.Facts!.Single().Slot, c.Facts!.Single().Text));
        Assert.Equal(47, report.Hours.Count);
    }

    [Fact]
    public void City_is_found_and_rounded()
    {
        var place = OpenMeteo.ReadPlace("""{"results":[{"name":"Alaçatı","latitude":38.28123,"longitude":26.37456,"country":"Türkiye","admin1":"İzmir"}]}""");
        Assert.Equal(new WeatherPlace("Alaçatı", "İzmir", 38.28, 26.37), place);
        Assert.Null(OpenMeteo.ReadPlace("""{"generationtime_ms":0.1}"""));
        Assert.Contains("latitude=38.28&longitude=26.37&", OpenMeteo.Forecast(place!).AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("name=%C4%B0zmir%26x&", OpenMeteo.Search("İzmir&x").AbsoluteUri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("""{"error":true}""")]
    [InlineData("[]")]
    public void Unexpected_answer_is_a_json_error(string text) => Assert.ThrowsAny<JsonException>(() => OpenMeteo.ReadForecast(text));
}
