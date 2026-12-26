using System.Globalization;
using DynamicBaba.Core.Content;

namespace DynamicBaba.Downloads;

/// <param name="Progress">0 ile 1 arası; henüz bilinmiyorsa <c>null</c>.</param>
/// <param name="Note">Yüzdenin yanındaki kısa açıklama.</param>
public sealed record ProgressItem(string Id, string Name, double? Progress, string? Note = null, IslandIcon? Icon = null)
{
    public const string ContentId = "progress";
    private static readonly IslandIcon Glyph = new("\uE896");

    /// <returns>Süren iş yoksa <c>null</c>.</returns>
    public static IslandContent? Build(IReadOnlyList<ProgressItem> items)
    {
        if (items.Count == 0)
            return null;
        if (items is [var only])
            return new IslandContent(ContentId, only.Name, Join(only.Percent, only.Note), only.Icon ?? Glyph, Rounded(only.Progress));
        double[] known = [.. items.Select(i => i.Progress).OfType<double>()];
        return new IslandContent(ContentId, string.Create(CultureInfo.InvariantCulture, $"{items.Count} işlem"), Icon: Glyph,
            Progress: known.Length == 0 ? null : Rounded(known.Average()),
            Rows: [.. items.Select(i => new IslandRow(i.Id, i.Name, i.Percent ?? "", Rounded(i.Progress) ?? 0, i.Icon ?? Glyph, i.Note))]);
    }

    private string? Percent => Progress is { } p ? string.Create(CultureInfo.InvariantCulture, $"%{Math.Floor(p * 100)}") : null;

    /// <summary>Yazı değişmeden ada yeniden çizilmesin.</summary>
    private static double? Rounded(double? progress) => progress is { } p ? Math.Floor(p * 100) / 100 : null;

    private static string? Join(string? a, string? b) => a is null ? b : b is null ? a : $"{a} · {b}";
}
