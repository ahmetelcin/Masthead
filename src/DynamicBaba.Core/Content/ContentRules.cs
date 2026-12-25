using System.Buffers.Binary;

namespace DynamicBaba.Core.Content;

/// <summary>Modüllerden gelen veriyi adanın çizebileceği sınırlara indirger. Asla hata fırlatmaz.</summary>
public static class ContentRules
{
    public const int MaxId = 64;
    public const int MaxTitle = 80;
    public const int MaxText = 200;
    public const int MaxLabel = 24;
    public const int MaxActions = 3;
    public const int MaxPngBytes = 256 * 1024;
    public const int MaxPngSide = 512;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <returns>Temizlenmiş içerik; kimliği geçersizse <c>null</c>.</returns>
    public static IslandContent? Normalize(IslandContent? content)
    {
        if (content is null || !IsValidId(content.Id))
            return null;

        return content with
        {
            Title = Clip(content.Title, MaxTitle) ?? "",
            Text = Clip(content.Text, MaxText),
            Icon = Normalize(content.Icon),
            Progress = content.Progress is { } p && double.IsFinite(p) ? Math.Clamp(p, 0, 1) : null,
            Actions = Normalize(content.Actions),
        };
    }

    private static IslandAction[]? Normalize(IReadOnlyList<IslandAction>? actions)
    {
        // Modül listeyi sonradan değiştirebilir; kopyası alınır.
        var valid = actions?
            .Where(a => a is not null && IsValidId(a.Id))
            .Take(MaxActions)
            .Select(a => a with { Label = Clip(a.Label, MaxLabel) ?? a.Id, Icon = Normalize(a.Icon) })
            .ToArray();
        return valid is { Length: > 0 } ? valid : null;
    }

    private static IslandIcon? Normalize(IslandIcon? icon)
    {
        if (icon is null)
            return null;
        if (icon.Png is { } png && IsAcceptablePng(png))
            return new IslandIcon(Png: png);
        return icon.Glyph is { Length: > 0 and <= 2 } glyph ? new IslandIcon(glyph) : null;
    }

    /// <summary>Boyutu çözmeden, başlıktaki genişlik/yükseklikten okur; dev resimler hiç açılmaz.</summary>
    private static bool IsAcceptablePng(ReadOnlySpan<byte> png)
    {
        if (png.Length is < 24 or > MaxPngBytes || !png.StartsWith(PngSignature))
            return false;
        uint width = BinaryPrimitives.ReadUInt32BigEndian(png[16..]);
        uint height = BinaryPrimitives.ReadUInt32BigEndian(png[20..]);
        return width is > 0 and <= MaxPngSide && height is > 0 and <= MaxPngSide;
    }

    private static bool IsValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= MaxId;

    private static string? Clip(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        text = text.ReplaceLineEndings(" ").Trim();
        if (text.Length <= max)
            return text;
        int cut = max - 1;
        if (char.IsHighSurrogate(text[cut - 1]))
            cut--;
        return text[..cut] + "…";
    }
}
