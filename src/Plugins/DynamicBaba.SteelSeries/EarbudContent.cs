using System.Globalization;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Power;

namespace DynamicBaba.SteelSeries;

/// <summary>Kulaklıkların pili (yüzde). <c>null</c>: kutuda veya kapalı, değeri okunamıyor.</summary>
public sealed record EarbudBattery(int? Left, int? Right)
{
    /// <summary>Önce biten kulaklık önemlidir.</summary>
    public int? Lowest => new[] { Left, Right }.Min();
}

public static class EarbudContent
{
    public const string ContentId = "earbuds";

    private static readonly IslandIcon Icon = new("\uE7F6");

    /// <returns>Alıcı takılı değilse <c>null</c>.</returns>
    public static IslandContent? Build(EarbudBattery? earbuds)
    {
        if (earbuds is null)
            return null;
        int? lowest = earbuds.Lowest;
        return new IslandContent(ContentId, "Kulaklık", Icon: Icon, PanelOnly: true,
            Rows: [new IslandRow("earbuds", "Kulaklık", lowest is { } low ? Percent(low) : "", lowest / 100.0, Icon,
                lowest is null ? "Kutuda veya kapalı" : $"Sol {Side(earbuds.Left)} · Sağ {Side(earbuds.Right)}")],
            Facts: lowest is { } percent ? [new(ClosedSlot.Earbuds, Percent(percent), Icon)] : null,
            // Laptop pili varsa onun sayfasında durur.
            JoinTo: BatteryContent.Page);
    }

    public static IslandContent Low(EarbudBattery b) => new("earbuds-low", "Kulaklık pili azaldı",
        string.Join(" · ", new[] { b.Left is { } l ? $"Sol {Percent(l)}" : null, b.Right is { } r ? $"Sağ {Percent(r)}" : null }.OfType<string>()), Icon);

    private static string Side(int? percent) => percent is { } p ? Percent(p) : "kutuda";

    private static string Percent(int value) => string.Create(CultureInfo.InvariantCulture, $"%{value}");
}
