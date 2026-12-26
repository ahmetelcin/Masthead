using System.Text.Json;

namespace Masthead.Core.Store;

/// <param name="Rating">Hiç puan yoksa <c>null</c>.</param>
/// <param name="Reports">Şikâyet edilen yorum sayısı; yalnızca mağazanın sahibine gelir.</param>
public sealed record PluginStats(string Id, int Downloads, double? Rating, int Ratings, int Reports);

/// <param name="Owner">Yazan, mağazanın sahibi: adını taklit eden biri bu işareti alamaz.</param>
public sealed record StoreReview(string Id, string Name, int Stars, string Text, DateTimeOffset At, bool Mine, bool Owner, int Reports);

/// <param name="Name">Yorumlarda görünen ad; henüz seçilmediyse <c>null</c>.</param>
/// <param name="Suggested">Giriş yapılan hesaptaki ad.</param>
/// <param name="Owner">Başkasının yorumunu da silebilir.</param>
public sealed record StoreProfile(string? Name, string? Suggested, bool Owner);

/// <summary>Mağaza sunucusunun yanıtları. İçlerindeki yazıları başkaları yazdı: ayıklanır ve kısaltılır.</summary>
public static class StoreReviews
{
    public const int MaxText = 1000, MaxName = 30, MinName = 2, PageSize = 20;

    private sealed record Stats(string? Id, long Downloads, double? Rating, long Ratings, long Reports);

    private sealed record Row(string? Id, string? Name, int Stars, string? Body, DateTimeOffset At, bool Mine, bool Owner, long Reports);

    private sealed record Me(string? Name, string? Suggested, bool Owner);

    /// <exception cref="JsonException">Yanıt anlaşılmadı.</exception>
    public static IReadOnlyDictionary<string, PluginStats> ReadStats(string json) =>
        Read<Stats?[]>(json).OfType<Stats>().Where(s => s.Id is not null).DistinctBy(s => s.Id)
            .ToDictionary(s => s.Id!, s => new PluginStats(s.Id!, Number(s.Downloads), s.Ratings > 0 && s.Rating is { } r ? Math.Clamp(r, 1, 5) : null, Number(s.Ratings), Number(s.Reports)));

    /// <exception cref="JsonException">Yanıt anlaşılmadı.</exception>
    public static IReadOnlyList<StoreReview> ReadReviews(string json) =>
        [.. Read<Row?[]>(json).OfType<Row>().Where(r => Guid.TryParse(r.Id, out _)).Take(PageSize + 1)
            .Select(r => new StoreReview(r.Id!, Line(r.Name, MaxName) ?? "?", Math.Clamp(r.Stars, 1, 5), Clean(r.Body, MaxText), r.At, r.Mine, r.Owner, Number(r.Reports)))];

    /// <exception cref="JsonException">Yanıt anlaşılmadı.</exception>
    public static StoreProfile ReadProfile(string json) =>
        Read<Me?[]>(json).FirstOrDefault() is { } me ? new(Line(me.Name, MaxName), Line(me.Suggested, MaxName), me.Owner) : throw new JsonException();

    /// <returns>Sunucunun reddetme nedeni, ör. <c>name_length</c>.</returns>
    public static string? ReadError(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String ? message.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static int Number(long value) => (int)Math.Clamp(value, 0, int.MaxValue);

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web) ?? throw new JsonException();

    /// <summary>Satır sonu dışındaki denetim ve yön karakterleri yazıyı bozabilir ya da olduğundan başka gösterebilir.</summary>
    public static string Clean(string? text, int max)
    {
        string clean = string.Concat((text ?? "").Where(c => c == '\n' || !char.IsControl(c) && c is not (>= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069'))).Trim();
        return clean.Length > max ? clean[..max] : clean;
    }

    private static string? Line(string? text, int max) => Clean(text?.Replace('\n', ' '), max) is { Length: > 0 } line ? line : null;
}
