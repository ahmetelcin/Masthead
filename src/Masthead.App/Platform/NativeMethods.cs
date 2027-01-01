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
    public const uint SWP_NOZORDER = 0x4;
    public const uint SWP_NOACTIVATE = 0x10;

    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    public const uint EVENT_OBJECT_DESTROY = 0x8001;
    public const uint EVENT_OBJECT_HIDE = 0x8003;
    public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    public const int OBJID_WINDOW = 0;
    private const uint WINEVENT_OUTOFCONTEXT = 0;
    private const uint WINEVENT_SKIPOWNPROCESS = 2;

    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int DWMWA_CLOAKED = 14;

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

    public static bool IsKeyDown(int key) => GetAsyncKeyState(key) < 0;

    /// <summary>Sol veya sağ düğme; düğmeler yer değiştirmiş olabilir.</summary>
    public static bool IsMouseDown() => GetAsyncKeyState(0x01) < 0 || GetAsyncKeyState(0x02) < 0;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLastInputInfo(ref (uint Size, uint Time) info);

    /// <summary>Kullanıcının fareye ya da klavyeye son dokunuşundan bu yana geçen süre.</summary>
    public static TimeSpan IdleTime()
    {
        (uint Size, uint Time) info = (8, 0);
        return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds((uint)Environment.TickCount - info.Time) : TimeSpan.Zero;
    }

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
    private static unsafe partial int GetWindowTextW(nint hwnd, char* buffer, int length);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindow(nint window);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindWindowEx(nint parent, nint after, string? className, string? title);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint hwnd, out PixelRect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ClientToScreen(nint hwnd, ref (int X, int Y) at);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowDisplayAffinity(nint hwnd, uint affinity);

    /// <summary>Pencere ekran görüntüsünde ve ekranı yakalayan programlarda görünmez; kullanıcı görmeye devam eder.</summary>
    public static void SetUncaptured(nint hwnd, bool on) => SetWindowDisplayAffinity(hwnd, on ? 0x11u : 0);

    /// <summary>Pencerenin başlığı ve çerçevesi dışındaki yeri, ekran konumuyla.</summary>
    public static PixelRect? ClientArea(nint hwnd)
    {
        (int X, int Y) at = default;
        return GetClientRect(hwnd, out var size) && ClientToScreen(hwnd, ref at) ? new PixelRect(at.X, at.Y, at.X + size.Width, at.Y + size.Height) : null;
    }

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint hwnd, uint flags);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);

    public delegate void WinEventProc(nint hook, uint evt, nint hwnd, int objectId, int childId, uint thread, uint time);

    /// <param name="callback">Çağıran, kanca kaldırılana kadar canlı tutmalı.</param>
    public static nint HookEvents(uint min, uint max, WinEventProc callback, uint pid = 0, uint tid = 0) =>
        SetWinEventHook(min, max, 0, Marshal.GetFunctionPointerForDelegate(callback), pid, tid,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

    [LibraryImport("shell32.dll")]
    private static partial int SHQueryUserNotificationState(out int state);

    /// <summary>Öndeki program ekrana tek başına çiziyor; Minecraft'ın OpenGL tam ekranında da ölçüldü.</summary>
    public static bool IsExclusive()
    {
        const int direct3DFullScreen = 3;
        return SHQueryUserNotificationState(out int state) == 0 && state == direct3DFullScreen;
    }

    public static unsafe string GetClassName(nint hwnd)
    {
        char* buffer = stackalloc char[256];
        return new string(buffer, 0, GetClassNameW(hwnd, buffer, 256));
    }

    /// <summary>Windows'un sakladığı ad okunur; program yanıt vermese de beklenmez.</summary>
    public static unsafe string GetTitle(nint hwnd)
    {
        char* buffer = stackalloc char[256];
        return new string(buffer, 0, GetWindowTextW(hwnd, buffer, 256));
    }

    public static string ProcessName(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        return ProcessName((int)pid) ?? $"pid {pid}";
    }

    /// <returns>Bu arada kapandıysa <c>null</c>.</returns>
    public static string? ProcessName(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return null;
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

    public static nint MonitorOf(nint hwnd) => MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
}
