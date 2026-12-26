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

public sealed record LaptopBattery(int Percent, PowerState State, TimeSpan? Remaining = null);

public static class BatteryContent
{
    public const string ContentId = "battery";

    /// <summary>Bütün aygıtların pilini gösteren sayfa; Bluetooth ve eklentiler de buna katılır.</summary>
    public static ContentKey Page { get; } = new("battery", ContentId);

    private const string LaptopGlyph = "\uE7F8", BatteryGlyph = "\uE83F", ChargingGlyph = "\uE83E";

    public static IslandContent Build(LaptopBattery laptop) => new(ContentId, "Cihazlar", null, new IslandIcon(Glyph(laptop.State)), PanelOnly: true,
        Rows: [new IslandRow("laptop", "Laptop", Percent(laptop.Percent), laptop.Percent / 100.0, new(LaptopGlyph), Describe(laptop))],
        Facts: [new(ClosedSlot.Laptop, Percent(laptop.Percent), new(Glyph(laptop.State)))]);

    public static string Describe(LaptopBattery b) => b.State switch
    {
        PowerState.Charging => "Şarj oluyor",
        PowerState.OnBattery => b.Remaining is { } left && left >= TimeSpan.FromMinutes(1) ? $"Pilde, {Duration(left)} kaldı" : "Pilde",
        _ when b.Percent >= 99 => "Dolu, prizde",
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

    private static string Glyph(PowerState state) => state == PowerState.OnBattery ? BatteryGlyph : ChargingGlyph;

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
