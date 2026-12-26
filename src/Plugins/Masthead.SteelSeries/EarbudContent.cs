using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Power;

namespace Masthead.SteelSeries;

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
        return new IslandContent(ContentId, Texts.Get("earbuds"), Icon: Icon, PanelOnly: true,
            Rows: [new IslandRow("earbuds", Texts.Get("earbuds"), lowest is { } low ? Phrases.Percent(low) : "", lowest / 100.0, Icon,
                lowest is null ? Texts.Get("earbuds.away") : $"{Left(Side(earbuds.Left))} · {Right(Side(earbuds.Right))}")],
            Facts: lowest is { } percent ? [new(ClosedSlot.Earbuds, Phrases.Percent(percent), Icon)] : null,
            // Laptop pili varsa onun sayfasında durur.
            JoinTo: BatteryContent.Page);
    }

    public static IslandContent Low(EarbudBattery b) => new("earbuds-low", Texts.Get("earbuds.low"),
        string.Join(" · ", new[] { b.Left is { } l ? Left(Phrases.Percent(l)) : null, b.Right is { } r ? Right(Phrases.Percent(r)) : null }.OfType<string>()), Icon);

    private static string Left(string value) => Texts.Format("earbuds.left", ("value", value));

    private static string Right(string value) => Texts.Format("earbuds.right", ("value", value));

    private static string Side(int? percent) => percent is { } p ? Phrases.Percent(p) : Texts.Get("earbuds.inCase");
}
