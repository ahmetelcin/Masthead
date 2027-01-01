using System.ComponentModel;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Masthead.Sensor;
using Microsoft.Win32;

namespace Masthead.Performance;

/// <summary>
/// İsteyenin kurduğu sıcaklık hizmetinin ada tarafı: kurdurur, gerekince başlatır, yazdığı sayıyı okur.
/// Hizmet ada kapanınca kendisi durur.
/// </summary>
internal sealed partial class HeatSensor
{
    private const uint Connect = 1, QueryStatus = 4, Start = 0x10, Stopped = 1;
    private const int NeedsRestart = 3010;
    /// <summary>Art arda bu kadar açılıp okuyamayan hizmet seyrek denenir.</summary>
    private const int MostStarts = 5;
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(30), RetryFailed = TimeSpan.FromMinutes(15);

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public uint Type, State, Controls, ExitCode, SpecificCode, CheckPoint, WaitHint;
    }

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenSCManagerW(string? machine, string? database, uint access);

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenServiceW(nint manager, string name, uint access);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryServiceStatus(nint service, out ServiceStatus status);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool StartServiceW(nint service, uint count, nint arguments);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(nint handle);

    private long? _tried;
    private bool _started;
    /// <summary>Son okumadan beri hizmet kaç kez başlatıldı.</summary>
    private int _starts;

    /// <summary>Hizmet çalışamadıysa Windows'un verdiği hata kodu.</summary>
    public uint? Fault { get; private set; }

    /// <summary>Hizmet bu işlemciyi okuyabilir.</summary>
    public static bool IsSupported { get; } = Supports();

    public static bool IsInstalled
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + HeatSignal.Service);
            return key is not null;
        }
    }

    /// <summary>PawnIO zaten kurulu ve güncel; yalnızca hizmet eklenecek.</summary>
    public static bool HasDriver => PawnRelease.IsInstalled;

    private static bool Supports()
    {
        using var cpu = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return CpuHeat.Module(cpu?.GetValue("VendorIdentifier") as string, cpu?.GetValue("Identifier") as string) is not null;
    }

    /// <returns>Hizmet kurulu değilse veya henüz okumadıysa <c>null</c>.</returns>
    public float? Read()
    {
        try
        {
            // Açık tutulmaz; hizmet yeniden başlayınca eski bellek okunmasın.
            using var map = MemoryMappedFile.OpenExisting(HeatSignal.Map, MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, HeatSignal.Size, MemoryMappedFileAccess.Read);
            if (HeatSignal.Unpack(view.ReadInt64(0), HeatSignal.Now) is { } celsius)
            {
                (Fault, _starts) = (null, 0);
                return celsius;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Hizmet çalışmıyor.
        }
        Wake();
        return null;
    }

    private void Wake()
    {
        if (_tried is { } at && Stopwatch.GetElapsedTime(at) < (_starts < MostStarts ? Retry : RetryFailed))
            return;
        _tried = Stopwatch.GetTimestamp();
        nint manager = OpenSCManagerW(null, null, Connect), service = manager == 0 ? 0 : OpenServiceW(manager, HeatSignal.Service, QueryStatus | Start);
        if (service != 0)
        {
            if (QueryServiceStatus(service, out var status) && status.State == Stopped)
            {
                Fault = _started && status.ExitCode != 0 ? status.ExitCode : null;
                _started = StartServiceW(service, 0, 0);
                _starts++;
            }
            CloseServiceHandle(service);
        }
        if (manager != 0)
            CloseServiceHandle(manager);
    }

    /// <summary>Gerekiyorsa PawnIO'nun resmî kurulumunu indirir, sonra yönetici onayıyla kurar.</summary>
    /// <param name="folder">İndirilen dosyanın bir süre duracağı klasör.</param>
    /// <exception cref="HttpRequestException">İndirilemedi.</exception>
    /// <exception cref="IOException">Dosya yazılamadı veya beklenen dosya değil.</exception>
    public async Task<HeatStep> InstallAsync(string folder, CancellationToken ct)
    {
        string program = Path.Combine(Path.GetDirectoryName(typeof(HeatSensor).Assembly.Location)!, "sensor", "MastheadSensor.exe"),
            driver = Path.Combine(folder, "PawnIO_setup.exe");
        try
        {
            string arguments = "install";
            if (!PawnRelease.IsInstalled)
            {
                await DownloadAsync(driver, ct).ConfigureAwait(false);
                arguments += $" \"{driver}\"";
            }
            using var process = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = true });
            if (process is null)
                return HeatStep.Failed;
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            _tried = null;
            return process.ExitCode switch { 0 => HeatStep.None, NeedsRestart => HeatStep.Restart, _ => HeatStep.Failed };
        }
        catch (Win32Exception)
        {
            return HeatStep.None; // Kullanıcı vazgeçti.
        }
        finally
        {
            // PawnIO zaten kuruluysa klasör hiç açılmamıştır; olmayan klasörden silmek hata verir.
            if (File.Exists(driver))
                File.Delete(driver);
        }
    }

    private static async Task DownloadAsync(string path, CancellationToken ct)
    {
        using var web = new HttpClient { Timeout = TimeSpan.FromMinutes(2), MaxResponseContentBufferSize = PawnRelease.Bytes };
        byte[] file = await web.GetByteArrayAsync(PawnRelease.Address, ct).ConfigureAwait(false);
        // Kurulum da yönetici klasöründeki kopyayı yeniden denetler.
        if (Convert.ToHexString(SHA256.HashData(file)) != PawnRelease.Sha256)
            throw new IOException("The downloaded PawnIO setup isn't the expected file");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, file, ct).ConfigureAwait(false);
    }
}
