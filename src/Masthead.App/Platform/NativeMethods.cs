using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Masthead.Core.Display;

[assembly: DisableRuntimeMarshalling]

namespace Masthead.App.Platform;

internal static partial class NativeMethods
{
    public const int GWL_STYLE = -16;
    public const int GWL_EXSTYLE = -20;
    public const nint WS_CAPTION = 0x00C00000;
    public const nint WS_THICKFRAME = 0x00040000;
    public const nint WS_EX_TOPMOST = 0x8;
    public const nint WS_EX_TRANSPARENT = 0x20;
    public const nint WS_EX_TOOLWINDOW = 0x80;
    public const uint GW_HWNDNEXT = 2;
    public const uint GW_HWNDPREV = 3;
    public const nint WS_EX_NOACTIVATE = 0x08000000;

    public const int WM_MOUSEACTIVATE = 0x0021;
    public const int WM_DISPLAYCHANGE = 0x007E;
    public const int WM_DPICHANGED = 0x02E0;
    public const int MA_NOACTIVATE = 3;

    public const nint HWND_TOPMOST = -1;
    public const uint SWP_NOSIZE = 0x1;
    public const uint SWP_NOMOVE = 0x2;
    public const uint SWP_NOACTIVATE = 0x10;

    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    public const uint EVENT_OBJECT_DESTROY = 0x8001;
    public const uint EVENT_OBJECT_HIDE = 0x8003;
    public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    public const int OBJID_WINDOW = 0;
    private const uint WINEVENT_OUTOFCONTEXT = 0;
    private const uint WINEVENT_SKIPOWNPROCESS = 2;

    private const uint MONITOR_DEFAULTTOPRIMARY = 1;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int DWMWA_CLOAKED = 14;

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public PixelRect rcMonitor;
        public PixelRect rcWork;
        public uint dwFlags;
    }

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    public static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out (int X, int Y) at);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int key);

    public static (int X, int Y) CursorPosition() => GetCursorPos(out var at) ? at : default;

    /// <summary>Ctrl tek başına basılı; AltGr, Ctrl ve Alt birlikte sayılır.</summary>
    public static bool IsCtrlDown() => GetAsyncKeyState(0x11) < 0 && GetAsyncKeyState(0x12) >= 0;

    /// <summary>Sol veya sağ düğme; düğmeler yer değiştirmiş olabilir.</summary>
    public static bool IsMouseDown() => GetAsyncKeyState(0x01) < 0 || GetAsyncKeyState(0x02) < 0;

    [LibraryImport("user32.dll")]
    public static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    public static partial nint GetTopWindow(nint parent);

    [LibraryImport("user32.dll")]
    public static partial nint GetWindow(nint hwnd, uint command);

    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsIconic(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsZoomed(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(nint hwnd, out PixelRect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnhookWinEvent(nint hook);

    [LibraryImport("user32.dll")]
    private static partial nint SetWinEventHook(uint min, uint max, nint module, nint callback, uint pid, uint tid, uint flags);

    [LibraryImport("user32.dll")]
    private static unsafe partial int GetClassNameW(nint hwnd, char* buffer, int length);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(long point, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint hwnd, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoW(nint monitor, ref MONITORINFO info);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);

    public delegate void WinEventProc(nint hook, uint evt, nint hwnd, int objectId, int childId, uint thread, uint time);

    /// <param name="callback">Çağıran, kanca kaldırılana kadar canlı tutmalı.</param>
    public static nint HookEvents(uint min, uint max, WinEventProc callback, uint pid = 0, uint tid = 0) =>
        SetWinEventHook(min, max, 0, Marshal.GetFunctionPointerForDelegate(callback), pid, tid,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

    public static unsafe string GetClassName(nint hwnd)
    {
        char* buffer = stackalloc char[256];
        return new string(buffer, 0, GetClassNameW(hwnd, buffer, 256));
    }

    public static string ProcessName(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) // Bu arada kapanmış.
        {
            return $"pid {pid}";
        }
    }

    /// <summary>Görünen (küçültülmüş de olabilir) penceresi olan süreçler.</summary>
    public static HashSet<int> WindowProcesses()
    {
        var found = new HashSet<int>();
        nint hwnd = GetTopWindow(0);
        for (int i = 0; hwnd != 0 && i < 2000; i++, hwnd = GetWindow(hwnd, GW_HWNDNEXT))
        {
            if (IsWindowVisible(hwnd) && (GetWindowLongPtr(hwnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) == 0
                && GetWindowThreadProcessId(hwnd, out uint pid) != 0)
                found.Add((int)pid);
        }
        return found;
    }

    /// <summary>
    /// Windows bazen etkinleşen sıradan bir pencereyi "her zaman üstte" olanların üstüne koyuyor.
    /// Yalnızca bu bozulmuşsa sırayı düzeltir; öteki üstte duranlarla yarışılmaz.
    /// </summary>
    public static void KeepOnTop(nint hwnd)
    {
        nint above = GetWindow(hwnd, GW_HWNDPREV);
        for (int i = 0; above != 0 && i < 2000; i++, above = GetWindow(above, GW_HWNDPREV))
        {
            if ((GetWindowLongPtr(above, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0 || !IsWindowVisible(above) || IsCloaked(above))
                continue;
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            return;
        }
    }

    public static bool IsCloaked(nint hwnd) =>
        DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0;

    public static nint PrimaryMonitor() => MonitorFromPoint(0, MONITOR_DEFAULTTOPRIMARY);

    /// <summary>İkinci monitör; yoksa ana monitör.</summary>
    public static nint SecondaryMonitor()
    {
        var second = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => !s.Primary);
        return second is null ? PrimaryMonitor()
            : MonitorFromPoint((uint)second.Bounds.X | (long)second.Bounds.Y << 32, MONITOR_DEFAULTTOPRIMARY);
    }

    public static nint MonitorOf(nint hwnd) => MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);

    public static (PixelRect Bounds, double Scale) Describe(nint monitor)
    {
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(monitor, ref info);
        double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        return (info.rcMonitor, scale);
    }
}
