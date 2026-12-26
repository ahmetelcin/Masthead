using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using DynamicBaba.Core.Audio;

namespace DynamicBaba.App.Platform;

[GeneratedComInterface, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
internal partial interface IAudioSessionManager2
{
    void GetAudioSessionControl(nint session, uint flags, out nint control);
    void GetSimpleAudioVolume(nint session, uint flags, out nint volume);
    IAudioSessionEnumerator GetSessionEnumerator();
}

[GeneratedComInterface, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
internal partial interface IAudioSessionEnumerator
{
    int GetCount();
    IAudioSessionControl2 GetSession(int index);
}

[GeneratedComInterface, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
internal partial interface IAudioSessionControl2
{
    int GetState();
    nint GetDisplayName();
    void SetDisplayName(nint name, in Guid context);
    nint GetIconPath();
    void SetIconPath(nint path, in Guid context);
    Guid GetGroupingParam();
    void SetGroupingParam(in Guid group, in Guid context);
    void RegisterAudioSessionNotification(nint events);
    void UnregisterAudioSessionNotification(nint events);
    nint GetSessionIdentifier();
    nint GetSessionInstanceIdentifier();
    [PreserveSig] int GetProcessId(out uint processId);
    [PreserveSig] int IsSystemSoundsSession();
}

[GeneratedComInterface, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
internal partial interface ISimpleAudioVolume
{
    void SetMasterVolume(float level, in Guid context);
    float GetMasterVolume();
    void SetMute(int muted, in Guid context);
    int GetMute();
}

/// <summary>
/// Bütün çıkış aygıtlarında ses açan programlar. Sonar her kanal için ayrı aygıt kurduğundan
/// yalnızca varsayılana bakmak yetmez.
/// </summary>
internal sealed class AudioSessions
{
    private const int Render = 0, ActiveDevice = 1, ActiveSession = 1, ExpiredSession = 2;

    private readonly IMMDeviceEnumerator _devices = DefaultOutput.CreateEnumerator();
    private readonly Dictionary<string, (string Name, byte[]? Icon)> _apps = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Ses çıkaran veya penceresi açık programlar; arka plan yardımcıları listeyi doldurmaz.</summary>
    public IReadOnlyList<AppVolume> Read()
    {
        var windowed = NativeMethods.WindowProcesses().Select(Describe).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return [.. Sessions().GroupBy(s => s.App, StringComparer.Ordinal).Where(g => windowed.Contains(g.Key) || g.Any(s => s.Active)).Select(g =>
        {
            var (name, icon) = App(g.Key, g.First().Pid);
            // Birden çok sesi olan programda çalanın değeri gösterilir.
            var shown = g.OrderByDescending(s => s.Active).First().Volume;
            return new AppVolume(g.Key, name, Math.Clamp(shown.GetMasterVolume(), 0, 1), shown.GetMute() != 0, g.Any(s => s.Active), icon);
        })];
    }

    /// <summary>Programın adı ve simgesi; bir kez okunur.</summary>
    public (string Name, byte[]? Icon) App(string id, int pid)
    {
        if (!_apps.TryGetValue(id, out var app))
            _apps[id] = app = ReadApp(pid);
        return app;
    }

    public void SetLevel(string app, double level) => Change(app, v => v.SetMasterVolume((float)level, Guid.Empty));

    public void SetMuted(string app, bool muted) => Change(app, v => v.SetMute(muted ? 1 : 0, Guid.Empty));

    private void Change(string app, Action<ISimpleAudioVolume> change)
    {
        foreach (var session in Sessions().Where(s => s.App == app))
            change(session.Volume);
    }

    private List<(string App, int Pid, bool Active, ISimpleAudioVolume Volume)> Sessions()
    {
        var result = new List<(string, int, bool, ISimpleAudioVolume)>();
        _devices.EnumAudioEndpoints(Render, ActiveDevice, out var devices);
        for (int i = 0, count = devices.GetCount(); i < count; i++)
        {
            devices.Item(i).Activate(typeof(IAudioSessionManager2).GUID, 23 /* CLSCTX_ALL */, 0, out object manager);
            var sessions = ((IAudioSessionManager2)manager).GetSessionEnumerator();
            for (int j = 0, total = sessions.GetCount(); j < total; j++)
            {
                var session = sessions.GetSession(j);
                int state = session.GetState();
                if (state == ExpiredSession || session.IsSystemSoundsSession() == 0 || session.GetProcessId(out uint pid) < 0 || // Paylaşılan oturum sıfır olmayan bir başarı kodu verir.
                    pid == 0)
                    continue;
                if (Describe((int)pid) is { } app)
                    result.Add((app, (int)pid, state == ActiveSession, (ISimpleAudioVolume)session));
            }
        }
        return result;
    }

    /// <returns>Programın kimliği; gösterilmeyecekse <c>null</c>.</returns>
    internal static string? Describe(int pid)
    {
        if (pid == Environment.ProcessId)
            return null; // Adanın bildirim sesi.
        try
        {
            using var process = Process.GetProcessById(pid);
            string id = process.ProcessName.ToLowerInvariant();
            // Sonar bütün kanalları kulaklığa kendisi çalar, audiodg de Windows'un ses motorudur; uygulama sayılmazlar.
            if (id == "audiodg" || id.StartsWith("steelseries", StringComparison.Ordinal))
                return null;
            return id;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) // Bu arada kapanmış.
        {
            return null;
        }
    }

    internal static (string Name, byte[]? Icon) ReadApp(int pid)
    {
        string fallback = Describe(pid) ?? "?";
        try
        {
            using var process = Process.GetProcessById(pid);
            string path = process.MainModule!.FileName;
            string? name = FileVersionInfo.GetVersionInfo(path).FileDescription;
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            using var bitmap = icon?.ToBitmap();
            using var png = new MemoryStream();
            bitmap?.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            return (string.IsNullOrWhiteSpace(name) ? fallback : name, bitmap is null ? null : png.ToArray());
        }
        catch (Exception) // Yönetici olarak çalışan programın dosyası okunamaz; adı yeter.
        {
            return (fallback, null);
        }
    }
}
