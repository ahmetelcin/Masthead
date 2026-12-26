namespace Masthead.App.Platform;

/// <summary>Kurulum ve kaldırma programı çalışan adayı bununla kapattırır; böylece ayarlar yazılır, Windows eski hâline döner.</summary>
internal sealed class QuitSignal : IDisposable
{
    private readonly EventWaitHandle _event;
    private readonly RegisteredWaitHandle _wait;

    /// <param name="name">installer/Masthead.iss ile aynı olmalı.</param>
    /// <param name="quit">Havuz thread'inde çağrılır.</param>
    public QuitSignal(string name, Action quit)
    {
        _event = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        _wait = ThreadPool.RegisterWaitForSingleObject(_event, (_, _) => quit(), null, Timeout.Infinite, executeOnlyOnce: true);
    }

    public void Dispose()
    {
        _wait.Unregister(null);
        _event.Dispose();
    }
}
