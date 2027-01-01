using System.IO;
using System.Runtime.InteropServices;
using Masthead.Core.Power;
using Microsoft.Win32.SafeHandles;

namespace Masthead.SteelSeries;

/// <summary>Arctis GameBuds'ın pilini USB alıcısından okur. Aygıtın ayarına dokunmaz.</summary>
internal static partial class GameBuds
{
    private const uint GENERIC_READ_WRITE = 0xC0000000, FILE_SHARE_READ_WRITE = 3, OPEN_EXISTING = 3, FILE_FLAG_OVERLAPPED = 0x40000000;
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(1.5);
    private static readonly Guid HidInterface = new("4d1e55b2-f16f-11cf-88cb-001111000030");

    [LibraryImport("cfgmgr32.dll")]
    private static partial int CM_Get_Device_Interface_List_SizeW(out int length, in Guid id, nint device, uint flags);

    [LibraryImport("cfgmgr32.dll")]
    private static unsafe partial int CM_Get_Device_Interface_ListW(in Guid id, nint device, char* buffer, int length, uint flags);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    /// <summary>Takılı alıcının yolu. Yalnızca Windows'un listesine bakar, aygıta bir şey sormaz.</summary>
    public static unsafe string? FindReceiver()
    {
        if (CM_Get_Device_Interface_List_SizeW(out int length, HidInterface, 0, 0) != 0 || length <= 1)
            return null;
        var buffer = new char[length];
        fixed (char* p = buffer)
        {
            // Arada aygıt takılırsa liste sığmaz; sonraki okumada görülür.
            if (CM_Get_Device_Interface_ListW(HidInterface, 0, p, length, 0) != 0)
                return null;
        }
        return new string(buffer).Split('\0')
            .FirstOrDefault(path => path.Contains(GameBudsProtocol.HardwareId, StringComparison.OrdinalIgnoreCase));
    }

    /// <returns>Alıcı yanıt vermediyse <c>null</c>.</returns>
    public static async Task<EarbudBattery?> ReadAsync(string path, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ReplyTimeout);
        try
        {
            using var handle = CreateFileW(path, GENERIC_READ_WRITE, FILE_SHARE_READ_WRITE, 0, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, 0);
            if (handle.IsInvalid)
                return null;
            await using var stream = new FileStream(handle, FileAccess.ReadWrite, bufferSize: 0, isAsync: true);
            await stream.WriteAsync(GameBudsProtocol.CreateQuery(), timeout.Token);
            var report = new byte[GameBudsProtocol.ReportLength];
            while (true)
            {
                int read = await stream.ReadAsync(report, timeout.Token);
                if (read == 0)
                    return null; // Alıcı çıkarıldı.
                if (GameBudsProtocol.Parse(report.AsSpan(0, read)) is { } battery)
                    return battery;
            }
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return null;
        }
    }
}
