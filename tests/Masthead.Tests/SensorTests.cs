using Masthead.Core.Content;
using Masthead.Performance;
using Masthead.Sensor;

namespace Masthead.Tests;

public class SensorTests
{
    [Theory]
    [InlineData("GenuineIntel", "Intel64 Family 6 Model 151 Stepping 2", CpuHeat.Intel)]
    [InlineData("AuthenticAMD", "AMD64 Family 25 Model 80 Stepping 0", CpuHeat.Amd)]
    [InlineData("AuthenticAMD", "AMD64 Family 26 Model 68 Stepping 0", CpuHeat.Amd)]
    [InlineData("AuthenticAMD", "AMD64 Family 21 Model 2 Stepping 0", null)]
    [InlineData("GenuineIntel", "Intel64 Family 15 Model 6 Stepping 5", null)]
    [InlineData("GenuineIntel", "Family", null)]
    [InlineData(null, null, null)]
    public void Only_known_processors_are_read(string? vendor, string? identifier, string? module) => Assert.Equal(module, CpuHeat.Module(vendor, identifier));

    [Theory]
    [InlineData(0x88240000, 0x00640000, 64f)] // Sınır 100, 36 derece kalmış.
    [InlineData(0x08240000, 0x00640000, 64f)]
    [InlineData(0x88000000, 0x00640000, 100f)]
    [InlineData(0x08000000, 0x00640000, null)] // Okunmamış.
    [InlineData(0x88240000, 0, null)]
    public void Intel_counts_down_from_the_limit(ulong status, ulong target, float? celsius) => Assert.Equal(celsius, CpuHeat.FromIntel(status, target));

    [Theory]
    [InlineData(520u << 21, "AMD Ryzen 5 3600", 65f)]
    [InlineData(912u << 21 | 0x80000, "AMD Ryzen 7 7700X", 65f)]
    [InlineData(912u << 21 | 0x30000, "AMD Ryzen 9 9950X", 65f)]
    [InlineData(520u << 21, "AMD Ryzen 7 2700X", 55f)]
    [InlineData(520u << 21, "AMD Ryzen 7 1800X", 45f)]
    [InlineData(520u << 21, null, 65f)]
    [InlineData(0u, "AMD Ryzen 5 3600", null)]
    public void Amd_corrections_are_applied(uint raw, string? name, float? celsius) => Assert.Equal(celsius, CpuHeat.FromAmd(raw, name));

    [Fact]
    public void Published_heat_is_the_average_of_the_last_four()
    {
        var steady = new SteadyHeat();
        Assert.Equal(60, steady.Add(60));
        Assert.Equal([65, 70, 70, 75], new float[] { 70, 80, 70, 80 }.Select(steady.Add));
    }

    [Theory]
    [InlineData("oem101.inf", "ServiceBinary = %13%\\PawnIO.sys", true)]
    [InlineData("OEM7.INF", "[Files]\r\npawnio.sys,,,2\r\n", true)]
    [InlineData("oem101.inf", "ServiceBinary = %13%\\other.sys", false)]
    [InlineData("oem101.inf", "NotPawnIO.sys", false)]
    [InlineData("oem101.inf", "PawnIO.system", false)]
    [InlineData("usb.inf", "PawnIO.sys", false)] // Windows'un kendi sürücüsü.
    [InlineData("oem1.inf /force", "PawnIO.sys", false)]
    [InlineData("..\\oem1.inf", "PawnIO.sys", false)]
    public void Only_the_pawnio_package_is_removed(string name, string inf, bool expected) => Assert.Equal(expected, DriverPackage.IsPawn(name, inf));

    [Fact]
    public void Leftover_package_is_found_through_its_service()
    {
        string folder = Directory.CreateTempSubdirectory("masthead-inf").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "oem5.inf"), "%13%\\PawnIO.sys", System.Text.Encoding.Unicode);
            File.WriteAllText(Path.Combine(folder, "oem6.inf"), "%13%\\other.sys");
            Assert.Equal(["oem5.inf"], DriverPackage.Find(new[] { "oem5.inf", "oem6.inf", "oem7.inf" }, folder));
            Assert.Equal(["oem5.inf"], DriverPackage.Find("oem5.inf", folder));
            Assert.Empty(DriverPackage.Find(null, folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Signal_expires_and_ignores_nonsense()
    {
        const long Now = 90L * 24 * 3600 * 1000;
        long value = HeatSignal.Pack(64.5f, Now);
        Assert.Equal(64.5f, HeatSignal.Unpack(value, Now + 2000));
        Assert.Null(HeatSignal.Unpack(value, Now + 10_000));
        Assert.Null(HeatSignal.Unpack(value, Now - 1));
        Assert.Null(HeatSignal.Unpack(0, 0));
        Assert.Null(HeatSignal.Unpack(HeatSignal.Pack(0, Now), Now));
        Assert.Null(HeatSignal.Unpack(HeatSignal.Pack(200, Now), Now));
    }

    [Fact]
    public void Page_warns_before_installing_a_driver()
    {
        var r = new PerformanceReadings { CpuUsage = 10 };
        IslandContent Page(HeatStep step) => PerformanceContent.Page(r, _ => true, FrameAccess.Ask, step);
        string[] Actions(HeatStep step) => [.. Page(step).Actions!.Select(a => a.Id)];
        Assert.Equal([PerformanceContent.HeatAction, PerformanceContent.AllowAction], Actions(HeatStep.Ask));
        Assert.Equal([PerformanceContent.InstallAction, PerformanceContent.CancelAction], Actions(HeatStep.Confirm));
        Assert.Equal([PerformanceContent.AllowAction], Actions(HeatStep.Busy));
        Assert.Contains(PerformanceContent.HeatAction, Actions(HeatStep.Failed));
        var warning = Page(HeatStep.Confirm);
        Assert.StartsWith("Uyarı", warning.Title, StringComparison.Ordinal);
        Assert.Contains("PawnIO", warning.LongText, StringComparison.Ordinal);
        Assert.DoesNotContain("PawnIO", PerformanceContent.Page(r, _ => true, heat: HeatStep.Confirm, driver: false).LongText, StringComparison.Ordinal);
        Assert.False(PerformanceContent.Same(Page(HeatStep.Ask), Page(HeatStep.Confirm)));
        foreach (var step in Enum.GetValues<HeatStep>())
        {
            // Sınıra takılıp kısalan yazı olmasın.
            var page = Page(step);
            var sent = ContentRules.Normalize(page)!;
            Assert.Equal((page.Title, page.Text, page.LongText), (sent.Title, sent.Text, sent.LongText));
            Assert.Equal(page.Actions!.Select(a => a.Label), sent.Actions!.Select(a => a.Label));
        }
        Assert.Null(PerformanceContent.HeatResult(HeatStep.None, installed: false)); // Vazgeçti.
        Assert.NotNull(PerformanceContent.HeatResult(HeatStep.None, installed: true));
    }
}
