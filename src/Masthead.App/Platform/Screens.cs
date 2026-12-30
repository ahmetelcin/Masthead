using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Masthead.Core.Display;

namespace Masthead.App.Platform;

/// <summary>Bağlı ekranlar.</summary>
internal static unsafe partial class Screens
{
    private const int NameLength = 32;
    private const uint Primary = 1, InterfaceName = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFOEXW
    {
        public int cbSize;
        public PixelRect rcMonitor, rcWork;
        public uint dwFlags;
        public fixed char szDevice[NameLength];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAY_DEVICEW
    {
        public int cb;
        public fixed char DeviceName[NameLength];
        public fixed char DeviceString[128];
        public uint StateFlags;
        public fixed char DeviceID[128];
        public fixed char DeviceKey[128];
    }

    public static IReadOnlyList<ScreenInfo> Read()
    {
        var handles = new List<nint>();
        var list = GCHandle.Alloc(handles);
        EnumDisplayMonitors(0, 0, &Add, GCHandle.ToIntPtr(list));
        list.Free();
        return [.. handles.Select(Describe).OfType<ScreenInfo>().OrderBy(s => s.Number)];
    }

    [UnmanagedCallersOnly]
    private static int Add(nint monitor, nint dc, PixelRect* bounds, nint list)
    {
        ((List<nint>)GCHandle.FromIntPtr(list).Target!).Add(monitor);
        return 1;
    }

    private static ScreenInfo? Describe(nint monitor)
    {
        var info = new MONITORINFOEXW { cbSize = Unsafe.SizeOf<MONITORINFOEXW>() };
        if (!GetMonitorInfoW(monitor, &info))
            return null; // Bu arada çıkarılmış.
        double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        string name = new(info.szDevice);
        var device = new DISPLAY_DEVICEW { cb = Unsafe.SizeOf<DISPLAY_DEVICEW>() };
        // "\\.\DISPLAY2" takılma sırasına göre değişebilir; aygıt yolu değişmez.
        string id = EnumDisplayDevicesW(info.szDevice, 0, &device, InterfaceName) ? new(device.DeviceID) : "";
        int number = int.TryParse(name[(name.LastIndexOf('Y') + 1)..], CultureInfo.InvariantCulture, out int n) ? n : 0;
        return new ScreenInfo(id is "" ? name : id, number, monitor, info.rcMonitor, scale, (info.dwFlags & Primary) != 0) { Work = info.rcWork };
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplayMonitors(nint dc, nint clip, delegate* unmanaged<nint, nint, PixelRect*, nint, int> callback, nint data);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoW(nint monitor, MONITORINFOEXW* info);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplayDevicesW(char* device, uint index, DISPLAY_DEVICEW* found, uint flags);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
}
