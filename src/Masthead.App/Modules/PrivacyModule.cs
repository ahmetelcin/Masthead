using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Masthead.App.Platform;
using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Core.Privacy;

namespace Masthead.App.Modules;

/// <summary>
/// Mikrofonu ve kamerayı kullanan programlar. Windows'un kayıt defterindeki kullanım kaydı yeni sürümlerde
/// güncellenmediği için mikrofon ses oturumlarından, kamera Windows'un izleyicisinden okunur.
/// </summary>
internal sealed class PrivacyModule(Microphones microphones) : IIslandModule
{
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(2), GamePoll = TimeSpan.FromSeconds(5), NoticeTime = TimeSpan.FromSeconds(3);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly SensorAlerts _alerts = new();
    private CameraMonitor? _camera;
    private IIslandContext? _context;

    public string Id => PrivacyContent.ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        microphones.Changed += Wake;
        var (captures, programs) = (new CaptureSessions(), new AudioSessions());
        try
        {
            _camera = new CameraMonitor(Wake);
        }
        catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException)
        {
            context.Log($"Couldn't watch the camera, only the microphone will be shown: {e.Message}");
        }

        (string, SensorUse)[] shown = [];
        bool wasMuted = false;
        string? error = null;
        while (true)
        {
            try
            {
                var apps = PrivacyContent.Merge(captures.Read().Select(r => App(r.App, r.Pid, SensorUse.Microphone))
                    .Concat((_camera?.Users ?? []).Select(pid => AudioSessions.Describe(pid) is { } id ? App(id, pid, SensorUse.Camera) : null).OfType<SensorApp>()));
                bool muted = microphones.Refresh() == true;
                (string, SensorUse)[] next = [.. apps.Select(a => (a.Id, a.Uses))];
                if (muted != wasMuted || !next.SequenceEqual(shown))
                {
                    if (PrivacyContent.Build(apps, muted) is { } content)
                        context.Publish(content);
                    else
                        context.Remove(PrivacyContent.ContentId);
                    (shown, wasMuted) = (next, muted);
                }
                if (_alerts.Check(apps, DateTimeOffset.Now, muted) is { } started)
                    context.Notify(started, NoticeTime, dropWhenHidden: true);
                error = null;
            }
            catch (COMException e)
            {
                // Aygıt tam o anda çıkarılmış olabilir. Aynı hata günlüğü doldurmasın.
                if (error != e.Message)
                    context.Log($"Couldn't read microphone use: {e.Message}");
                error = e.Message;
            }
            await _wake.WaitAsync(GameMode.Slower(Poll, GamePoll), ct);
        }

        SensorApp App(string id, int pid, SensorUse use)
        {
            var (name, icon) = programs.App(id, pid);
            return new SensorApp(id, name, use, icon);
        }
    }

    private void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Zaten uyanmak üzere.
        }
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        try
        {
            if (actionId is PrivacyContent.MuteAction or PrivacyContent.UnmuteAction)
                microphones.Set(actionId == PrivacyContent.MuteAction);
            else if (actionId is PrivacyContent.MicrophoneAccess or PrivacyContent.CameraAccess)
                Process.Start(new ProcessStartInfo(actionId == PrivacyContent.CameraAccess ? "ms-settings:privacy-webcam" : "ms-settings:privacy-microphone") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is COMException or Win32Exception)
        {
            _context?.Log($"Action failed ({actionId}): {e.Message}");
        }
        if (contentId == PrivacyContent.StartedId)
            _context?.Remove(contentId); // Hapın işi bitti.
        Wake();
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        microphones.Changed -= Wake;
        _camera?.Dispose();
        return ValueTask.CompletedTask;
    }
}
