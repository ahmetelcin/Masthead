using System.Globalization;
using System.Text.Json;

namespace Masthead.Core.Weather;

/// <param name="Region">Aynı adlı şehirleri ayırmak için: il veya ülke.</param>
public sealed record WeatherPlace(string Name, string Region, double Latitude, double Longitude);

/// <param name="Code">Dünya Meteoroloji Örgütü'nün hava kodu.</param>
public sealed record WeatherHour(DateTimeOffset At, double Degrees, int Code, bool IsDay);

public sealed record WeatherDay(DateOnly Date, double High, double Low, int Code);

/// <param name="Offset">Şehrin saat farkı; saatler oranın saatiyle yazılır.</param>
public sealed record WeatherReport(double Degrees, double Feels, int Code, bool IsDay, IReadOnlyList<WeatherHour> Hours, IReadOnlyList<WeatherDay> Days, TimeSpan Offset);

/// <summary>Open-Meteo'nun adresleri ve yanıtları. Dışarı yalnızca şehir adı ve onun yuvarlanmış konumu gönderilir.</summary>
public static class OpenMeteo
{
    public const string SearchHost = "https://geocoding-api.open-meteo.com", ForecastHost = "https://api.open-meteo.com";
    private const int DayCount = 6;

    public static Uri Search(string city, string host = SearchHost) => new($"{host}/v1/search?name={Uri.EscapeDataString(city)}&count=1&language={Languages.Language.Code}&format=json");

    public static Uri Forecast(WeatherPlace place, string host = ForecastHost) => new(string.Create(CultureInfo.InvariantCulture,
        $"{host}/v1/forecast?latitude={place.Latitude:0.0#}&longitude={place.Longitude:0.0#}&current=temperature_2m,apparent_temperature,weather_code,is_day&hourly=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days={DayCount}&timeformat=unixtime"));

    /// <returns>Böyle bir şehir yoksa <c>null</c>.</returns>
    /// <exception cref="JsonException">Yanıt beklenen biçimde değil.</exception>
    public static WeatherPlace? ReadPlace(string json) => Read(json, root =>
    {
        if (!root.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            return null;
        var first = results[0];
        string name = first.GetProperty("name").GetString()!;
        string Text(string field) => first.TryGetProperty(field, out var value) ? value.GetString() ?? "" : "";
        string region = Text("admin1") is { Length: > 0 } admin && admin != name ? admin : Text("country");
        // Şehir için iki basamak (yaklaşık bir kilometre) yeter.
        return new WeatherPlace(name, region, Math.Round(first.GetProperty("latitude").GetDouble(), 2), Math.Round(first.GetProperty("longitude").GetDouble(), 2));
    });

    /// <exception cref="JsonException">Yanıt beklenen biçimde değil.</exception>
    public static WeatherReport ReadForecast(string json) => Read(json, root =>
    {
        var offset = TimeSpan.FromSeconds(root.GetProperty("utc_offset_seconds").GetInt32());
        var (now, hourly, daily) = (root.GetProperty("current"), root.GetProperty("hourly"), root.GetProperty("daily"));
        DateTimeOffset At(JsonElement seconds) => DateTimeOffset.FromUnixTimeSeconds(seconds.GetInt64()).ToOffset(offset);
        // Uzak saatlerin değeri boş gelebilir.
        var hours = Rows(hourly, "time", "temperature_2m", "weather_code", "is_day").Select(r => new WeatherHour(At(r[0]), r[1].GetDouble(), r[2].GetInt32(), r[3].GetInt32() == 1));
        var days = Rows(daily, "time", "temperature_2m_max", "temperature_2m_min", "weather_code").Select(r => new WeatherDay(DateOnly.FromDateTime(At(r[0]).DateTime), r[1].GetDouble(), r[2].GetDouble(), r[3].GetInt32()));
        return new WeatherReport(now.GetProperty("temperature_2m").GetDouble(), now.GetProperty("apparent_temperature").GetDouble(),
            now.GetProperty("weather_code").GetInt32(), now.GetProperty("is_day").GetInt32() == 1, [.. hours], [.. days], offset);
    });

    private static IEnumerable<JsonElement[]> Rows(JsonElement table, params string[] columns)
    {
        var lists = columns.Select(c => table.GetProperty(c).EnumerateArray().ToArray()).ToArray();
        return Enumerable.Range(0, lists.Min(l => l.Length)).Select(i => lists.Select(l => l[i]).ToArray()).Where(r => r.All(v => v.ValueKind == JsonValueKind.Number));
    }

    private static T Read<T>(string json, Func<JsonElement, T> read)
    {
        using var document = JsonDocument.Parse(json);
        try
        {
            return read(document.RootElement);
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException or ArgumentOutOfRangeException)
        {
            throw new JsonException("The weather response has an unexpected format", e);
        }
    }
}
