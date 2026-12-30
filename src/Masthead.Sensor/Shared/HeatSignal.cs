using System.Runtime.InteropServices;

namespace Masthead.Sensor;

/// <summary>Hizmetin adaya verdiği tek sayı: okunduğu an (bilgisayar açıldığından beri ms) ve sıcaklık (0,1 °C) bir arada.</summary>
internal static class HeatSignal
{
    public const string Service = "MastheadSensor", Map = @"Global\Masthead.CpuTemperature";
    public const int Size = sizeof(long);
    private const long Fresh = 10_000;

    /// <summary>Environment.TickCount64 değil: o, .NET 11'den beri uyku süresini saymaz, iki taraf ayrışırdı.</summary>
    public static long Now => (long)GetTickCount64();

    [DllImport("kernel32.dll")]
    private static extern ulong GetTickCount64();

    public static long Pack(float celsius, long now) => now << 16 | (ushort)Math.Round(celsius * 10);

    /// <returns>Değer yoksa veya eskiyse <c>null</c>.</returns>
    public static float? Unpack(long value, long now)
    {
        long age = now - (value >> 16);
        return value != 0 && age is >= 0 and < Fresh && (value & 0xFFFF) / 10f is var celsius && CpuHeat.IsReal(celsius) ? celsius : null;
    }
}
