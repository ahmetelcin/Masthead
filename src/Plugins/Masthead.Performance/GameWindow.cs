using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Masthead.Performance;

/// <summary>Önde ekranı kaplayan oyun.</summary>
internal static partial class GameWindow
{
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

    /// <returns>Öndeki pencere ekranı kaplamıyorsa veya oyun olamayacak bir programsa <c>null</c>.</returns>
    public static (uint Process, string Name)? Find()
    {
        nint window = GetForegroundWindow();
        var monitor = new Monitor { Size = Marshal.SizeOf<Monitor>() };
        if (window == 0 || !GetWindowRect(window, out var r) || !GetMonitorInfo(MonitorFromWindow(window, 2), ref monitor))
            return null;
        var screen = monitor.Bounds;
        if (r.Left > screen.Left || r.Top > screen.Top || r.Right < screen.Right || r.Bottom < screen.Bottom)
            return null;
        _ = GetWindowThreadProcessId(window, out uint process);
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
