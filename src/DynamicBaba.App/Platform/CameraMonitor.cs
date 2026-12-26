using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace DynamicBaba.App.Platform;

[GeneratedComInterface, Guid("39DC7F4A-B141-4719-813C-A7F46162A2B8")]
internal partial interface IMFSensorProcessActivity
{
    int GetProcessId();
    int GetStreamingState();
}

[GeneratedComInterface, Guid("3E8C4BE1-A8C2-4528-90DE-2851BDE5FEAD")]
internal partial interface IMFSensorActivityReport
{
    void GetFriendlyName(nint name, int length, out int written);
    void GetSymbolicLink(nint link, int length, out int written);
    int GetProcessCount();
    IMFSensorProcessActivity GetProcessActivity(int index);
}

[GeneratedComInterface, Guid("683F7A5E-4A19-43CD-B1A9-DBF4AB3F7777")]
internal partial interface IMFSensorActivitiesReport
{
    int GetCount();
    IMFSensorActivityReport GetActivityReport(int index);
}

[GeneratedComInterface, Guid("DE5072EE-DBE3-46DC-8A87-B6F631194751")]
internal partial interface IMFSensorActivitiesReportCallback
{
    void OnActivitiesReport(IMFSensorActivitiesReport report);
}

[GeneratedComInterface, Guid("D0CEF145-B3F4-4340-A2E5-7A5080CA05CB")]
internal partial interface IMFSensorActivityMonitor
{
    void Start();
    void Stop();
}

/// <summary>Kameradan görüntü alan programları Windows haber verir; kameranın kendisi hiç açılmaz.</summary>
[GeneratedComClass]
internal sealed partial class CameraMonitor : IMFSensorActivitiesReportCallback, IDisposable
{
    private const uint Version = 0x00020070, Lite = 1;

    private readonly IMFSensorActivityMonitor _monitor;
    private readonly Action _changed;
    private volatile IReadOnlyList<int> _users = [];

    /// <exception cref="COMException">Windows izleyiciyi veremedi.</exception>
    public CameraMonitor(Action changed)
    {
        _changed = changed;
        Marshal.ThrowExceptionForHR(MFStartup(Version, Lite));
        Marshal.ThrowExceptionForHR(MFCreateSensorActivityMonitor(this, out _monitor));
        _monitor.Start();
    }

    /// <summary>Şu an görüntü alan süreçler.</summary>
    public IReadOnlyList<int> Users => _users;

    public void OnActivitiesReport(IMFSensorActivitiesReport report)
    {
        var users = new HashSet<int>();
        for (int i = 0, cameras = report.GetCount(); i < cameras; i++)
        {
            var camera = report.GetActivityReport(i);
            for (int j = 0, processes = camera.GetProcessCount(); j < processes; j++)
            {
                var process = camera.GetProcessActivity(j);
                if (process.GetStreamingState() != 0)
                    users.Add(process.GetProcessId());
            }
        }
        _users = [.. users];
        _changed();
    }

    public void Dispose()
    {
        try
        {
            _monitor.Stop();
        }
        catch (COMException)
        {
            // Zaten durmuş.
        }
    }

    /// <summary>İzleyici Media Foundation açık değilken çalışmaz. Program kapanana kadar açık kalır.</summary>
    [LibraryImport("mfplat.dll")]
    private static partial int MFStartup(uint version, uint flags);

    [LibraryImport("mfsensorgroup.dll")]
    private static partial int MFCreateSensorActivityMonitor(IMFSensorActivitiesReportCallback callback, out IMFSensorActivityMonitor monitor);
}
