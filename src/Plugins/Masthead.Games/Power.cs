using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Masthead.Games;

internal static partial class Power
{
    /// <summary>Kapatırken zorlamaz: kaydedilmemiş işi olan program Windows'un kendi uyarısıyla durdurabilir.</summary>
    /// <returns>Başlatılamadıysa <c>false</c>.</returns>
    public static bool Run(PowerAction action)
    {
        if (action == PowerAction.Sleep)
            return SetSuspendState(false, false, false);
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/s /t 0") { CreateNoWindow = true, UseShellExecute = false });
            return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    [LibraryImport("powrprof.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate, [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool disableWake);
}
