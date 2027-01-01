using Masthead.Core.State;

namespace Masthead.App.Platform;

/// <summary>Tanınan oyunun öne gelip gitmesi. Oyun öteki ekranda açıkken başka bir programda yazı yazılabilir. Arayüz thread'inde kullanılır.</summary>
internal sealed class GameFront : IDisposable
{
    private readonly Func<ScreenApp?> _game;
    private readonly NativeMethods.WinEventProc _callback;
    private readonly nint _hook;
    private bool _on;

    public GameFront(Func<ScreenApp?> game)
    {
        _game = game;
        _callback = (_, _, _, _, _, _, _) => Update();
        _hook = NativeMethods.HookEvents(NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND, _callback);
    }

    public event Action<bool>? Changed;

    public void Update()
    {
        NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out uint front);
        bool on = front != 0 && _game()?.Process == front;
        if (on == _on)
            return;
        _on = on;
        Changed?.Invoke(on);
    }

    public void Dispose()
    {
        NativeMethods.UnhookWinEvent(_hook);
        GC.KeepAlive(_callback);
    }
}
