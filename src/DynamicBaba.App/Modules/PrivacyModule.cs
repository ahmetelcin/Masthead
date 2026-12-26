using System.Runtime.InteropServices;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.Privacy;

namespace DynamicBaba.App.Modules;

/// <summary>
/// Mikrofonu ve kamerayı kullanan programlar. Windows'un kayıt defterindeki kullanım kaydı yeni sürümlerde
/// güncellenmediği için mikrofon ses oturumlarından, kamera Windows'un izleyicisinden okunur.
/// </summary>
public sealed class PrivacyModule : IIslandModule
{
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(2), NoticeTime = TimeSpan.FromSeconds(3);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly SensorAlerts _alerts = new();
    private CameraMonitor? _camera;

    public string Id => PrivacyContent.ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        var (microphones, programs) = (new CaptureSessions(), new AudioSessions());
        try
        {
            _camera = new CameraMonitor(Wake);
        }
        catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException)
        {
            context.Log($"Kamera izlenemiyor, yalnızca mikrofon gösterilecek: {e.Message}");
        }

        (string, SensorUse)[] shown = [];
        string? error = null;
        while (true)
        {
            try
            {
                var apps = PrivacyContent.Merge(microphones.Read().Select(r => App(r.App, r.Pid, SensorUse.Microphone))
                    .Concat((_camera?.Users ?? []).Select(pid => AudioSessions.Describe(pid) is { } id ? App(id, pid, SensorUse.Camera) : null).OfType<SensorApp>()));
                (string, SensorUse)[] next = [.. apps.Select(a => (a.Id, a.Uses))];
                if (!next.SequenceEqual(shown))
                {
                    if (PrivacyContent.Build(apps) is { } content)
                        context.Publish(content);
                    else
                        context.Remove(PrivacyContent.ContentId);
                    shown = next;
                }
                if (_alerts.Check(apps, DateTimeOffset.Now) is { } started)
                    context.Notify(started, NoticeTime, transient: true);
                error = null;
            }
            catch (COMException e)
            {
                // Aygıt tam o anda çıkarılmış olabilir. Aynı hata günlüğü doldurmasın.
                if (error != e.Message)
                    context.Log($"Mikrofon kullanımı okunamadı: {e.Message}");
                error = e.Message;
            }
            await _wake.WaitAsync(Poll, ct);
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

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;

    public ValueTask DisposeAsync()
    {
        _camera?.Dispose();
        return ValueTask.CompletedTask;
    }
}
