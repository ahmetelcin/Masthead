using Masthead.Core.Content;
using Masthead.GHelper;

namespace Masthead.Tests;

public class GHelperPluginTests
{
    private static AsusSensors Full => new(70, 55, false, 3000, 2800)
    {
        MidFan = 2000,
        Gpu = new(45, 62.4, 3L << 30, 8L << 30, 1650),
    };

    private static GHelperConfig Config(string json) => GHelperConfig.Parse(json)!;

    [Fact]
    public void Reads_gpu_mode_and_charge_limit()
    {
        var c = Config("""{"performance_mode":1,"gpu_mode":2,"gpu_auto":0,"charge_limit":80,"charge_full":0}""");
        Assert.Equal((1, 2, false, 80, false), (c.Mode, c.GpuMode, c.GpuAuto, c.ChargeLimit, c.ChargeFull));
    }

    [Fact]
    public void Unknown_values_are_not_shown()
    {
        var c = Config("""{"gpu_mode":7,"charge_limit":20}""");
        Assert.Null(c.GpuMode);
        Assert.Null(c.ChargeLimit);
        Assert.Null(Config("{}").GpuMode);
    }

    [Theory]
    [InlineData("""{"gpu_mode":0}""", "Eco")]
    [InlineData("""{"gpu_mode":1}""", "Standart")]
    [InlineData("""{"gpu_mode":2}""", "Ultimate")]
    [InlineData("""{"gpu_mode":0,"gpu_auto":1}""", "Optimize · Eco")]
    [InlineData("""{"gpu_mode":1,"gpu_auto":1}""", "Optimize · Standart")]
    [InlineData("""{"gpu_mode":2,"gpu_auto":1}""", "Ultimate")]
    public void Names_the_gpu_mode(string json, string expected) =>
        Assert.Equal(expected, AsusContent.GpuModeName(Config(json)));

    [Fact]
    public void Shows_every_row_within_the_limits()
    {
        var c = AsusContent.Build("Turbo", Full, true, Config("""{"performance_mode":1,"gpu_mode":1,"charge_limit":80}"""), canSelect: true)!;
        Assert.Equal(["cpu", "gpu", "gpu-load", "gpu-memory", "mid-fan", "gpu-mode", "charge"], c.Rows!.Select(r => r.Id));
        Assert.Equal(["70 °C", "55 °C", "%45 · 62 W", "3,0 / 8,0 GB", "", "Standart", "%80"], c.Rows!.Select(r => r.Text));
        Assert.Equal("1650 MHz", c.Rows![2].Note);
        Assert.Equal(0.45, c.Rows![2].Value);
        Assert.Equal(["mode-2", "mode-0", "mode-1", "next"], c.Actions!.Select(a => a.Id));
        Assert.Equal("mode-1", Assert.Single(c.Actions!, a => a.Selected).Id);
        Assert.Equal(c.Rows!.Count, ContentRules.Normalize(c)!.Rows!.Count);
    }

    [Fact]
    public void Full_charge_is_named() =>
        Assert.Equal("Bir kez tam dolum", AsusContent.Build(null, null, false, Config("""{"charge_limit":60,"charge_full":1}"""))!.Rows![0].Text);

    [Fact]
    public void Every_switch_hides_its_part()
    {
        var config = Config("""{"performance_mode":1,"gpu_mode":1,"charge_limit":80}""");
        IslandContent? With(string off) => AsusContent.Build("Turbo", Full, true, config, AsusOptions.From(id => id != off), canSelect: true);
        string[] Rows(string off) => [.. With(off)!.Rows!.Select(r => r.Id)];

        Assert.DoesNotContain("cpu", With("cpu-temp")!.Rows!.Where(r => r.Text.Length > 0).Select(r => r.Id));
        Assert.Equal("", With("gpu-temp")!.Rows!.FirstOrDefault(r => r.Id == "gpu")?.Text ?? "");
        Assert.All(With("fans")!.Rows!.Take(2), r => Assert.Null(r.Note));
        Assert.DoesNotContain("mid-fan", Rows("fans"));
        Assert.Equal("62 W", With("gpu-load")!.Rows!.Single(r => r.Id == "gpu-load").Text);
        Assert.Equal("%45", With("gpu-power")!.Rows!.Single(r => r.Id == "gpu-load").Text);
        Assert.Null(With("gpu-clock")!.Rows!.Single(r => r.Id == "gpu-load").Note);
        Assert.DoesNotContain("gpu-memory", Rows("gpu-memory"));
        Assert.DoesNotContain("gpu-mode", Rows("gpu-mode"));
        Assert.DoesNotContain("charge", Rows("charge-limit"));
        Assert.Equal(["next"], With("mode-buttons")!.Actions!.Select(a => a.Id));
        Assert.DoesNotContain("next", With("next-mode")!.Actions!.Select(a => a.Id));
        var hidden = With("show-mode")!;
        Assert.Equal("Isı ve fanlar", hidden.Title);
        Assert.DoesNotContain(hidden.Facts!, f => f.Slot == ClosedSlot.Mode);
        Assert.Null(AsusContent.Build("Turbo", null, false, null, AsusOptions.From(_ => false)));
    }

    [Fact]
    public void Sleeping_gpu_shows_no_readings()
    {
        var c = AsusContent.Build(null, new AsusSensors(60, null, true, null, null), false)!;
        Assert.Equal(["cpu", "gpu"], c.Rows!.Select(r => r.Id));
        Assert.Equal("uykuda", c.Rows![1].Text);
        Assert.Equal(GpuQuery.None, AsusOptions.From(_ => false).Query);
        Assert.Equal(GpuQuery.Temperature, AsusOptions.From(id => id == "gpu-temp").Query);
    }

    [Fact]
    public void Direct_shortcuts_need_the_defaults()
    {
        Assert.True(Config("{}").HasDirectShortcuts);
        Assert.True(Config("""{"skip_hotkeys":0,"modifier_keybind_alt":""}""").HasDirectShortcuts);
        Assert.False(Config("""{"skip_hotkeys":1}""").HasDirectShortcuts);
        Assert.False(Config("""{"modifier_keybind_alt":"win-alt"}""").HasDirectShortcuts);
        Assert.False(Config("""{"keybind_profile_1":65}""").HasDirectShortcuts);
    }

    [Theory]
    [InlineData("mode-2", 2, 0x7F)]
    [InlineData("mode-0", 0, 0x80)]
    [InlineData("mode-1", 1, 0x81)]
    public void Modes_map_to_the_documented_keys(string action, int mode, int key) =>
        Assert.Equal((mode, (ushort)key), (ModeKeys.Find(action)!.Mode, ModeKeys.Find(action)!.Key));

    [Fact]
    public void Heat_needs_a_lasting_high_temperature_and_waits_before_repeating()
    {
        var alarm = new HeatAlarm();
        bool At(int seconds, int? temperature) => alarm.Check(temperature, TimeSpan.FromSeconds(seconds));

        Assert.False(At(0, 97));
        Assert.False(At(2, 97));
        Assert.False(At(4, 97)); // Üç okuma ama henüz çok kısa.
        Assert.True(At(20, 97));
        Assert.False(At(30, 97));
        Assert.False(At(40, 80));
        Assert.False(At(50, 96));
        Assert.False(At(60, 96));
        Assert.False(At(70, 96)); // Tekrar aralığı dolmadı.
        Assert.False(At(700, 96)); // Arada uzun boşluk: baştan sayılır.
        Assert.False(At(710, 96));
        Assert.True(At(720, 96));
    }

    [Fact]
    public void A_missing_or_low_reading_breaks_the_streak()
    {
        var alarm = new HeatAlarm();
        Assert.False(alarm.Check(99, TimeSpan.Zero));
        Assert.False(alarm.Check(99, TimeSpan.FromSeconds(10)));
        Assert.False(alarm.Check(null, TimeSpan.FromSeconds(20)));
        Assert.False(alarm.Check(99, TimeSpan.FromSeconds(30)));
        Assert.False(alarm.Check(99, TimeSpan.FromSeconds(40)));
        Assert.False(alarm.Check(HeatAlarm.Threshold - 1, TimeSpan.FromSeconds(50)));
    }

    [Fact]
    public void Manifest_lists_grouped_settings()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder(), "plugin.json")));
        var groups = doc.RootElement.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("id").GetString()).ToHashSet();
        var settings = doc.RootElement.GetProperty("settings").EnumerateArray().ToArray();
        Assert.Equal("1.2", doc.RootElement.GetProperty("version").GetString());
        Assert.All(settings, s => Assert.Contains(s.GetProperty("group").GetString(), groups));
        Assert.Equal(AsusOptions.Ids.Order(StringComparer.Ordinal), settings.Select(s => s.GetProperty("id").GetString()!).Order(StringComparer.Ordinal));
    }

    private static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "../../src/Plugins/Masthead.GHelper");
}
