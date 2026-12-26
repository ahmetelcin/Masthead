using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DynamicBaba.App.Platform;

/// <summary>Mikrofondan ses alan programlar. Sık sorulur; bu yüzden aygıtlar her seferinde yeniden açılmaz.</summary>
internal sealed class CaptureSessions
{
    private const int Capture = 1, ActiveDevice = 1, ActiveSession = 1;
    /// <summary>Yeni takılan mikrofon en geç bu sürede fark edilir.</summary>
    private static readonly TimeSpan DeviceAge = TimeSpan.FromSeconds(10);

    private readonly IMMDeviceEnumerator _devices = DefaultOutput.CreateEnumerator();
    private IAudioSessionManager2[] _managers = [];
    private long? _readAt;

    public IReadOnlyList<(string App, int Pid)> Read()
    {
        if (_readAt is not { } at || Stopwatch.GetElapsedTime(at) > DeviceAge)
        {
            _managers = Managers();
            _readAt = Stopwatch.GetTimestamp();
        }
        var found = new List<(string, int)>();
        try
        {
            foreach (var manager in _managers)
            {
                var sessions = manager.GetSessionEnumerator();
                for (int i = 0, count = sessions.GetCount(); i < count; i++)
                {
                    var session = sessions.GetSession(i);
                    if (session.GetState() == ActiveSession && session.GetProcessId(out uint pid) >= 0 && pid != 0 && AudioSessions.Describe((int)pid) is { } app)
                        found.Add((app, (int)pid));
                }
            }
        }
        catch (COMException)
        {
            _readAt = null; // Aygıt çıkarılmış; sonraki soruda baştan açılır.
            throw;
        }
        return found;
    }

    private IAudioSessionManager2[] Managers()
    {
        _devices.EnumAudioEndpoints(Capture, ActiveDevice, out var devices);
        var managers = new IAudioSessionManager2[devices.GetCount()];
        for (int i = 0; i < managers.Length; i++)
        {
            devices.Item(i).Activate(typeof(IAudioSessionManager2).GUID, 23 /* CLSCTX_ALL */, 0, out object manager);
            managers[i] = (IAudioSessionManager2)manager;
        }
        return managers;
    }
}
