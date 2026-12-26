using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.Privacy;

/// <summary>Mikrofonu veya kamerayı o an kullanan program.</summary>
public sealed record SensorApp(string Id, string Name, SensorUse Uses, byte[]? Icon = null);

/// <summary>Kullanım sürerken duran sayfa; kapalı adadaki noktalar da buradan gelir.</summary>
public static class PrivacyContent
{
    public const string ModuleId = "privacy", ContentId = "sensors";

    public static ContentKey Page { get; } = new(ModuleId, ContentId);

    /// <summary>İkisini de kullanan program tek satır olur.</summary>
    public static IReadOnlyList<SensorApp> Merge(IEnumerable<SensorApp> uses) =>
        [.. uses.GroupBy(u => u.Id, StringComparer.Ordinal)
            .Select(g => g.First() with { Uses = g.Aggregate(SensorUse.None, (all, u) => all | u.Uses) })
            .Where(a => a.Uses != SensorUse.None).OrderBy(a => a.Name, StringComparer.CurrentCulture)];

    /// <returns>Kullanan yoksa <c>null</c>.</returns>
    public static IslandContent? Build(IReadOnlyList<SensorApp> apps)
    {
        if (apps.Count == 0)
            return null;
        var all = apps.Aggregate(SensorUse.None, (sum, a) => sum | a.Uses);
        return new IslandContent(ContentId, Name(all), "şu an kullanılıyor", Icon(all), PanelOnly: true,
            Rows: [.. apps.Select(a => new IslandRow(a.Id, a.Name, Name(a.Uses), Icon: a.Icon is { } png ? new IslandIcon(Png: png) : Icon(a.Uses)))])
        {
            Sensors = all,
        };
    }

    /// <summary>Kullanmaya yeni başlayanların hapı.</summary>
    public static IslandContent Started(IReadOnlyList<SensorApp> apps)
    {
        var all = apps.Aggregate(SensorUse.None, (sum, a) => sum | a.Uses);
        string what = all switch
        {
            SensorUse.Microphone => "Mikrofonu",
            SensorUse.Camera => "Kamerayı",
            _ => "Mikrofonu ve kamerayı",
        };
        return new IslandContent("started", string.Join(", ", apps.Select(a => a.Name)), $"{what} kullanıyor", Icon(all));
    }

    private static string Name(SensorUse uses) => uses switch
    {
        SensorUse.Microphone => "Mikrofon",
        SensorUse.Camera => "Kamera",
        _ => "Mikrofon ve kamera",
    };

    private static IslandIcon Icon(SensorUse uses) => new(uses.HasFlag(SensorUse.Camera) ? "\uE714" : "\uE720");
}
