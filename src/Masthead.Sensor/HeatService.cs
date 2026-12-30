using System.ComponentModel;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

namespace Masthead.Sensor;

/// <summary>
/// İşlemci sıcaklığını saniyede bir okuyup herkesin yalnızca okuyabildiği bir belleğe yazar. Hiçbir komut, dosya veya ayar almaz.
/// Ada kapanınca kendiliğinden durur; ada yeniden gerekince başlatır.
/// </summary>
internal sealed class HeatService : ServiceBase
{
    private const uint PackageStatus = 0x1B1, CoreStatus = 0x19C, Target = 0x1A2, AmdTemperature = 0x59800;
    private const int Interval = 1000, CheckIsland = 15, MaxFailures = 30;

    private readonly ManualResetEvent _stop = new(false);
    private Thread? _reader;

    public HeatService() => ServiceName = HeatSignal.Service;

    protected override void OnStart(string[] args)
    {
        _reader = new Thread(Run) { IsBackground = true };
        _reader.Start();
    }

    protected override void OnStop()
    {
        _stop.Set();
        if (Thread.CurrentThread != _reader)
            _reader?.Join(5000);
    }

    private void Run()
    {
        try
        {
            Publish();
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException)
        {
            // Hata kodu hizmetin durumunda görünür: sc query MastheadSensor
            ExitCode = e is Win32Exception { NativeErrorCode: > 0 and var code } ? code : 1066;
        }
        if (!_stop.WaitOne(0))
            Stop();
    }

    private void Publish()
    {
        using var cpu = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        string? module = CpuHeat.Module(cpu?.GetValue("VendorIdentifier") as string, cpu?.GetValue("Identifier") as string),
            name = cpu?.GetValue("ProcessorNameString") as string;
        if (module is null)
            throw new Win32Exception(50); // Desteklenmiyor.
        using var driver = new PawnDriver(module);
        var security = new MemoryMappedFileSecurity();
        security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), MemoryMappedFileRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), MemoryMappedFileRights.Read, AccessControlType.Allow));
        using var map = MemoryMappedFile.CreateOrOpen(HeatSignal.Map, HeatSignal.Size, MemoryMappedFileAccess.ReadWrite, MemoryMappedFileOptions.None, security, HandleInheritability.None);
        using var view = map.CreateViewAccessor(0, HeatSignal.Size);
        using var bus = module == CpuHeat.Amd ? OpenBus() : null;
        var steady = new SteadyHeat();
        for (int turn = 1, failures = 0; failures < MaxFailures; turn++)
        {
            if (Read(driver, bus, name) is { } celsius)
            {
                view.Write(0, HeatSignal.Pack(steady.Add(celsius), HeatSignal.Now));
                failures = 0;
            }
            else
                failures++;
            if (_stop.WaitOne(Interval) || turn % CheckIsland == 0 && !IslandRuns())
                return;
        }
    }

    private static float? Read(PawnDriver driver, Mutex? bus, string? name)
    {
        if (bus is null)
        {
            if (driver.ReadMsr(Target) is not { } target)
                return null;
            return (driver.ReadMsr(PackageStatus) is { } package ? CpuHeat.FromIntel(package, target) : null)
                ?? (driver.ReadMsr(CoreStatus) is { } core ? CpuHeat.FromIntel(core, target) : null);
        }
        bool owned = false;
        try
        {
            owned = bus.WaitOne(100);
        }
        catch (AbandonedMutexException)
        {
            owned = true;
        }
        try
        {
            return owned && driver.ReadSmn(AmdTemperature) is { } raw ? CpuHeat.FromAmd((uint)raw, name) : null;
        }
        finally
        {
            if (owned)
                bus.ReleaseMutex();
        }
    }

    /// <summary>Donanım programlarının bu adresleri sırayla okumak için ortak kullandığı kilit.</summary>
    private static Mutex OpenBus()
    {
        var security = new MutexSecurity();
        security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.WorldSid, null), MutexRights.FullControl, AccessControlType.Allow));
        return new Mutex(false, @"Global\Access_PCI", out _, security);
    }

    private static bool IslandRuns()
    {
        var found = Process.GetProcessesByName("Masthead");
        foreach (var process in found)
            process.Dispose();
        return found.Length > 0;
    }
}
