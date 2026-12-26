using System.Text.Json;

namespace Masthead.Core.Store;

/// <summary>Bir kullanıcının geliştiriciye yazdığı; yalnızca mağazanın sahibi okuyabilir.</summary>
/// <param name="Contact">Yanıt için bıraktığı adres; bırakmadıysa <c>null</c>.</param>
public sealed record Feedback(string Id, string Text, string? Contact, string Version, string Windows, DateTimeOffset At)
{
    public const int MinText = 5, MaxText = 2000, MaxContact = 100, PageSize = 20;
    private const int MaxVersion = 30;

    private sealed record Row(string? Id, string? Body, string? Contact, string? Version, string? Windows, DateTimeOffset At);

    /// <exception cref="JsonException">Yanıt anlaşılmadı.</exception>
    public static IReadOnlyList<Feedback> Read(string json) =>
        [.. (JsonSerializer.Deserialize<Row?[]>(json, JsonSerializerOptions.Web) ?? throw new JsonException()).OfType<Row>().Where(r => Guid.TryParse(r.Id, out _)).Take(PageSize + 1)
            .Select(r => new Feedback(r.Id!, StoreReviews.Clean(r.Body, MaxText), Line(r.Contact, MaxContact), Line(r.Version, MaxVersion) ?? "?", Line(r.Windows, MaxVersion) ?? "?", r.At))];

    private static string? Line(string? text, int max) => StoreReviews.Clean(text?.Replace('\n', ' '), max) is { Length: > 0 } line ? line : null;
}
