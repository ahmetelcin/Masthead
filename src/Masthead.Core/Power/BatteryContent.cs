using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Power;

public enum PowerState
{
    OnBattery,
    Charging,
    /// <summary>Prizde ama şarj olmuyor: dolu veya sınırda.</summary>
    Holding,
}

public sealed record LaptopBattery(int Percent, PowerState State, TimeSpan? Remaining = null);

public static class BatteryContent
{
    public const string ContentId = "battery";

    /// <summary>Bütün aygıtların pilini gösteren sayfa; Bluetooth ve eklentiler de buna katılır.</summary>
    public static ContentKey Page { get; } = new("battery", ContentId);

    private const string LaptopGlyph = "\uE7F8", BatteryGlyph = "\uE83F", ChargingGlyph = "\uE83E";

    public static IslandContent Build(LaptopBattery laptop) => new(ContentId, Texts.Get("battery.title"), null, new IslandIcon(Glyph(laptop.State)), PanelOnly: true,
        Rows: [new IslandRow("laptop", "Laptop", Phrases.Percent(laptop.Percent), laptop.Percent / 100.0, new(LaptopGlyph), Describe(laptop))],
        Facts: [new(ClosedSlot.Laptop, Phrases.Percent(laptop.Percent), new(Glyph(laptop.State)))]);

    public static string Describe(LaptopBattery b) => b.State switch
    {
        PowerState.Charging => Texts.Get("battery.charging"),
        PowerState.OnBattery => b.Remaining is { } left && left >= TimeSpan.FromMinutes(1) ? Texts.Format("battery.left", ("time", Phrases.HoursAndMinutes((int)left.TotalMinutes))) : Texts.Get("battery.on"),
        _ when b.Percent >= 99 => Texts.Get("battery.full"),
        _ => Texts.Get("battery.idle"),
    };

    /// <returns>Prize takılınca veya çıkınca gösterilecek bildirim; ikisi de değilse <c>null</c>.</returns>
    public static IslandContent? PlugNotice(LaptopBattery? before, LaptopBattery now)
    {
        if (before is null || (before.State == PowerState.OnBattery) == (now.State == PowerState.OnBattery))
            return null;
        return new IslandContent("plug", now.State == PowerState.OnBattery ? Texts.Get("battery.unplugged") : Texts.Get("battery.plugged"),
            $"{Phrases.Percent(now.Percent)} · {Describe(now)}", new IslandIcon(Glyph(now.State)));
    }

    public static IslandContent LaptopLow(int percent) =>
        new("low", Texts.Get("battery.low"), Texts.Format("battery.percentLeft", ("percent", Phrases.Percent(percent))), new IslandIcon(BatteryGlyph));

    private static string Glyph(PowerState state) => state == PowerState.OnBattery ? BatteryGlyph : ChargingGlyph;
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
