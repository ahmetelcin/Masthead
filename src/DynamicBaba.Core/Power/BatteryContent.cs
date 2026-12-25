using System.Globalization;
using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.Power;

public enum PowerState
{
    OnBattery,
    Charging,
    /// <summary>Prizde ama şarj olmuyor: dolu veya sınırda.</summary>
    Holding,
}

/// <param name="Limit">Kullanıcının koyduğu şarj sınırı (yüzde); bilinmiyorsa <c>null</c>.</param>
public sealed record LaptopBattery(int Percent, PowerState State, TimeSpan? Remaining = null, int? Limit = null);

/// <summary>Kulaklıkların pili (yüzde). <c>null</c>: kutuda veya kapalı, değeri okunamıyor.</summary>
public sealed record EarbudBattery(int? Left, int? Right);

public static class BatteryContent
{
    public const string ContentId = "battery";

    private const string BatteryGlyph = "\uE83F", ChargingGlyph = "\uE83E", HeadsetGlyph = "\uE7F6";

    /// <summary>Pil sınıra gelince birkaç puan oynayabilir; Windows yüzdeyi yuvarlar.</summary>
    private const int LimitMargin = 3;

    /// <returns>Gösterecek pil yoksa <c>null</c>.</returns>
    public static IslandContent? Build(LaptopBattery? laptop, EarbudBattery? earbuds)
    {
        var rows = new List<IslandRow>();
        if (laptop is not null)
            rows.Add(Row("laptop", "Laptop", laptop.Percent));
        if (earbuds is { Left: null, Right: null })
            rows.Add(new IslandRow("earbuds", "Kulaklık", "Kutuda veya kapalı"));
        else if (earbuds is not null)
        {
            rows.Add(Side("left", "Sol kulaklık", earbuds.Left));
            rows.Add(Side("right", "Sağ kulaklık", earbuds.Right));
        }
        if (rows.Count == 0)
            return null;
        var facts = new List<IslandFact>();
        if (laptop is not null)
            facts.Add(new(ClosedSlot.Laptop, Percent(laptop.Percent), new(Glyph(laptop.State))));
        // Önce biten kulaklık önemlidir.
        if (new[] { earbuds?.Left, earbuds?.Right }.Min() is { } lowest)
            facts.Add(new(ClosedSlot.Earbuds, Percent(lowest), new(HeadsetGlyph)));
        return new IslandContent(ContentId, "Pil", laptop is null ? null : Describe(laptop),
            new IslandIcon(laptop is null ? HeadsetGlyph : Glyph(laptop.State)), PanelOnly: true, Rows: rows,
            Layout: IslandLayout.Number, Facts: facts);
    }

    public static string Describe(LaptopBattery b) => b.State switch
    {
        PowerState.Charging => "Şarj oluyor",
        PowerState.OnBattery => b.Remaining is { } left && left >= TimeSpan.FromMinutes(1) ? $"Pilde, {Duration(left)} kaldı" : "Pilde",
        _ when b.Percent >= 99 => "Dolu, prizde",
        _ when b.Limit is { } limit && Math.Abs(b.Percent - limit) <= LimitMargin => "Sınırda, prizde",
        _ => "Prizde, şarj olmuyor",
    };

    /// <returns>Prize takılınca veya çıkınca gösterilecek bildirim; ikisi de değilse <c>null</c>.</returns>
    public static IslandContent? PlugNotice(LaptopBattery? before, LaptopBattery now)
    {
        if (before is null || (before.State == PowerState.OnBattery) == (now.State == PowerState.OnBattery))
            return null;
        return new IslandContent("plug", now.State == PowerState.OnBattery ? "Prizden çıktı" : "Prize takıldı",
            $"{Percent(now.Percent)} · {Describe(now)}", new IslandIcon(Glyph(now.State)));
    }

    public static IslandContent LaptopLow(int percent) =>
        new("low", "Pil azaldı", $"{Percent(percent)} kaldı", new IslandIcon(BatteryGlyph));

    public static IslandContent EarbudsLow(EarbudBattery b) => new("earbuds-low", "Kulaklık pili azaldı",
        string.Join(" · ", new[] { b.Left is { } l ? $"Sol {Percent(l)}" : null, b.Right is { } r ? $"Sağ {Percent(r)}" : null }.OfType<string>()),
        new IslandIcon(HeadsetGlyph));

    private static string Glyph(PowerState state) => state == PowerState.OnBattery ? BatteryGlyph : ChargingGlyph;

    private static IslandRow Side(string id, string label, int? percent) =>
        percent is { } p ? Row(id, label, p) : new IslandRow(id, label, "Kutuda");

    private static IslandRow Row(string id, string label, int percent) => new(id, label, Percent(percent), percent / 100.0);

    private static string Percent(int value) => string.Create(CultureInfo.InvariantCulture, $"%{value}");

    private static string Duration(TimeSpan time)
    {
        int hours = (int)time.TotalHours;
        return hours == 0 ? $"{time.Minutes} dk" : time.Minutes == 0 ? $"{hours} sa" : $"{hours} sa {time.Minutes} dk";
    }
}

/// <summary>Pil %20 ve %10'a inince birer kez uyarır.</summary>
public sealed class LowBatteryWatch
{
    /// <summary>Yüzde eşikte gidip gelirken uyarı yinelenmesin.</summary>
    private const int Margin = 5;

    private static readonly int[] Levels = [10, 20];
    private int _warned = int.MaxValue;

    /// <returns>Şimdi uyarılmalıysa <c>true</c>.</returns>
    public bool Check(int percent, bool discharging = true)
    {
        if (!discharging || (_warned != int.MaxValue && percent > _warned + Margin))
            _warned = int.MaxValue;
        if (!discharging)
            return false;
        int level = Levels.FirstOrDefault(l => percent <= l, int.MaxValue);
        if (level >= _warned)
            return false;
        _warned = level;
        return true;
    }
}
