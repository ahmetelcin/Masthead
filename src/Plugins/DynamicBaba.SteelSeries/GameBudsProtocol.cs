namespace DynamicBaba.SteelSeries;

/// <summary>
/// Arctis GameBuds USB alıcısının durum sorgusu. Resmî belge yok; bayt düzeni
/// HeadsetControl projesinin bulgularından alındı (bkz. README), bu bilgisayarda doğrulandı.
/// </summary>
public static class GameBudsProtocol
{
    public const string HardwareId = "VID_1038&PID_230A&MI_03";

    /// <summary>Rapor numarası (0) dahil.</summary>
    public const int ReportLength = 65;

    private const byte StatusQuery = 0xB0, InUse = 0x03;

    public static byte[] CreateQuery()
    {
        var report = new byte[ReportLength];
        report[1] = StatusQuery;
        return report;
    }

    /// <returns>Rapor bu sorgunun yanıtı değilse <c>null</c>; alıcı başka raporlar da yollar.</returns>
    public static EarbudBattery? Parse(ReadOnlySpan<byte> report) =>
        report.Length < 8 || report[1] != StatusQuery ? null
        : new EarbudBattery(Side(report[4], report[6]), Side(report[5], report[7]));

    private static int? Side(byte status, byte percent) => status == InUse ? Math.Min((int)percent, 100) : null;
}
