using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Masthead.Performance;

/// <summary>Ekranı kaplayan oyun.</summary>
internal static partial class GameWindow
{
    private const uint Next = 2, Cloaked = 14;
    private const int ExtendedStyle = -20;
    /// <summary>Tıklanmayan, araç veya öne gelmeyen pencereler: başka programların göstergeleri.</summary>
    private const nint Overlay = 0x20 | 0x80 | 0x8000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Monitor
    {
        public int Size;
        public Rect Bounds, Work;
        public uint Flags;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Rect bounds);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint fallback);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref Monitor info);

    [LibraryImport("user32.dll")]
    private static partial nint GetTopWindow(nint parent);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint relation);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsZoomed(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindowLongPtrW(nint window, int index);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, uint size);

    /// <param name="anywhere">Önde oyun yoksa arkadakilere de bakılır: ada, öteki ekranda bir programla uğraşılırken açılmış olabilir.</param>
    /// <returns>Ekranı kaplayan ve oyun olabilecek bir program yoksa <c>null</c>.</returns>
    public static (uint Process, string Name)? Find(bool anywhere)
    {
        if (Read(GetForegroundWindow()) is { } front)
            return front;
        nint window = anywhere ? GetTopWindow(0) : 0;
        // Pencereler gezilirken sıra değişebilir; sınır sonsuz döngüyü önler.
        for (int i = 0; window != 0 && i < 2000; i++, window = GetWindow(window, Next))
        {
            if (IsWindowVisible(window) && !IsIconic(window) && !IsZoomed(window) && (GetWindowLongPtrW(window, ExtendedStyle) & Overlay) == 0
                && (DwmGetWindowAttribute(window, Cloaked, out int cloaked, sizeof(int)) != 0 || cloaked == 0) && Read(window) is { } game)
                return game;
        }
        return null;
    }

    private static (uint Process, string Name)? Read(nint window)
    {
        var monitor = new Monitor { Size = Marshal.SizeOf<Monitor>() };
        if (window == 0 || !GetWindowRect(window, out var r) || !GetMonitorInfo(MonitorFromWindow(window, 2), ref monitor))
            return null;
        var screen = monitor.Bounds;
        if (r.Left > screen.Left || r.Top > screen.Top || r.Right < screen.Right || r.Bottom < screen.Bottom)
            return null;
        _ = GetWindowThreadProcessId(window, out uint process);
        return Of(process);
    }

    /// <returns>Süreç kapanmışsa veya oyun olamayacak bir programsa <c>null</c>.</returns>
    public static (uint Process, string Name)? Of(uint process)
    {
        if (process == 0)
            return null;
        try
        {
            using var program = Process.GetProcessById((int)process);
            return GameProgram.CanBe(program.ProcessName) ? (process, program.ProcessName + ".exe") : null;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null; // Bu arada kapanmış.
        }
    }
}
