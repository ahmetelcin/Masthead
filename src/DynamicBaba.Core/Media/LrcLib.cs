using System.Text.Json;

namespace DynamicBaba.Core.Media;

/// <summary>
/// LRCLIB arama isteği ve yanıtı (https://lrclib.net/docs). Dışarı yalnızca şarkı ve sanatçı adı gider;
/// doğru kayıt süreye bakılarak burada seçilir.
/// </summary>
public static class LrcLib
{
    /// <summary>Aynı kaydın sonundaki sessizlik birkaç saniye değişebilir; daha farklısı başka bir sürümdür, sözler kayar.</summary>
    private static readonly TimeSpan MaxDifference = TimeSpan.FromSeconds(6);

    public static Uri Search(string title, string artist) =>
        new($"https://lrclib.net/api/search?track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}");

    /// <summary>Önce tam ad, bulunmazsa "- Remastered" ve "(feat. ...)" ekleri olmadan aranır.</summary>
    public static IEnumerable<string> Titles(string title)
    {
        yield return title;
        string plain = title;
        if (plain.IndexOf(" - ", StringComparison.Ordinal) is > 0 and var dash)
            plain = plain[..dash];
        if (plain.IndexOfAny(['(', '[']) is > 0 and var bracket)
            plain = plain[..bracket];
        plain = plain.Trim();
        if (plain.Length > 0 && plain != title)
            yield return plain;
    }

    /// <summary>Oynatıcı birden çok sanatçıyı virgülle verebilir; aramada ilki yeter.</summary>
    public static string MainArtist(string artist) =>
        artist.IndexOfAny([',', ';']) is > 0 and var end ? artist[..end].Trim() : artist.Trim();

    /// <returns>Süresi uyan zamanlı söz yoksa <c>null</c>.</returns>
    public static Lyrics? Pick(string json, TimeSpan duration)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return null;
        return doc.RootElement.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.Object)
            .Select(e => (
                Text: e.TryGetProperty("syncedLyrics", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null,
                Off: e.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number
                    ? Math.Abs(d.GetDouble() - duration.TotalSeconds) : double.MaxValue))
            .Where(e => e.Off <= MaxDifference.TotalSeconds)
            .OrderBy(e => e.Off)
            .Select(e => Lyrics.Parse(e.Text))
            .FirstOrDefault(l => l is not null);
    }
}
