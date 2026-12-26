using DynamicBaba.Core.Content;
using DynamicBaba.Core.Power;
using DynamicBaba.Core.State;
using DynamicBaba.GHelper;
using DynamicBaba.SteelSeries;

namespace DynamicBaba.Tests;

public class BatteryTests
{
    [Theory]
    [InlineData(100, PowerState.Holding, null, "Dolu, prizde")]
    [InlineData(80, PowerState.Holding, null, "Prizde, şarj olmuyor")]
    [InlineData(60, PowerState.Charging, null, "Şarj oluyor")]
    [InlineData(60, PowerState.OnBattery, 130, "Pilde, 2 sa 10 dk kaldı")]
    [InlineData(60, PowerState.OnBattery, 45, "Pilde, 45 dk kaldı")]
    [InlineData(60, PowerState.OnBattery, null, "Pilde")]
    public void Describes_state(int percent, PowerState state, int? minutes, string expected) =>
        Assert.Equal(expected, BatteryContent.Describe(new(percent, state, minutes is { } m ? TimeSpan.FromMinutes(m) : null)));

    [Fact]
    public void Shows_laptop_and_earbuds_on_one_page()
    {
        ContentKey laptop = BatteryContent.Page, earbuds = new("sonar", EarbudContent.ContentId);
        var m = new IslandStateMachine(new ContentOrder([]));
        m.Publish(earbuds, ContentRules.Normalize(EarbudContent.Build(new(null, 47)))!);
        Assert.Equal([earbuds], m.Current.Contents.Select(c => c.Key));
        m.Publish(laptop, ContentRules.Normalize(BatteryContent.Build(new(80, PowerState.Holding)))!);
        var page = Assert.Single(m.Current.Contents);
        Assert.Equal([("Laptop", "%80", 0.8, "Prizde, şarj olmuyor"), ("Kulaklık", "%47", 0.47, "Sol kutuda · Sağ %47")],
            page.Content.Rows!.Select(r => (r.Label, r.Text, r.Value, r.Note)));
        Assert.True(page.Content.PanelOnly);
        Assert.Equal("Kutuda veya kapalı", EarbudContent.Build(new(null, null))!.Rows![0].Note);
        Assert.Null(EarbudContent.Build(null));
    }

    [Fact]
    public void Notifies_only_when_the_plug_changes()
    {
        LaptopBattery battery = new(80, PowerState.OnBattery), limit = new(80, PowerState.Holding);
        Assert.Null(BatteryContent.PlugNotice(null, limit));
        Assert.Null(BatteryContent.PlugNotice(limit, limit with { State = PowerState.Charging }));
        Assert.Equal(("Prize takıldı", "%80 · Prizde, şarj olmuyor"), Text(BatteryContent.PlugNotice(battery, limit)!));
        Assert.Equal(("Prizden çıktı", "%80 · Pilde"), Text(BatteryContent.PlugNotice(limit, battery)!));
        static (string, string?) Text(IslandContent c) => (c.Title, c.Text);
    }

    [Fact]
    public void Warns_once_per_level()
    {
        var watch = new LowBatteryWatch();
        int[] warned = [.. new[] { 25, 20, 19, 21, 20, 11, 10, 9, 10, 3 }.Where(p => watch.Check(p))];
        Assert.Equal([20, 10], warned);
        Assert.False(watch.Check(9, discharging: false));
        Assert.True(watch.Check(9));
        Assert.False(watch.Check(60));
        Assert.True(watch.Check(18));
    }

    [Fact]
    public void Reads_earbud_report()
    {
        byte[] real = Convert.FromHexString("00B0010002030 02F0A0300001E00".Replace(" ", "", StringComparison.Ordinal));
        Assert.Equal(new EarbudBattery(null, 47), GameBudsProtocol.Parse(real));
        Assert.Null(GameBudsProtocol.Parse([0, 0x45, 0, 0, 3, 3, 50, 50]));
        Assert.Null(GameBudsProtocol.Parse([0, 0xB0]));
        Assert.Equal((65, 0, 0xB0), (GameBudsProtocol.CreateQuery().Length, GameBudsProtocol.CreateQuery()[0], GameBudsProtocol.CreateQuery()[1]));
    }

    [Theory]
    [InlineData("""{"performance_mode":0,"charge_limit":80}""", "Dengeli")]
    [InlineData("""{"performance_mode":3,"mode_name_3":"Oyun"}""", "Oyun")]
    [InlineData("""{"performance_mode":4,"charge_limit":0}""", "Özel 2")]
    [InlineData("""{}""", null)]
    public void Reads_ghelper_settings(string json, string? mode)
    {
        var config = GHelperConfig.Parse(json)!;
        Assert.Equal(mode, config.ModeName);
        Assert.Null(GHelperConfig.Parse(json[..^1]));
    }
}
