using System.Runtime.InteropServices;
using Masthead.App.Logging;
using Masthead.Core.State;

namespace Masthead.App.Platform;

/// <summary>Tanınan oyunun öne gelip gitmesi. Oyun öteki ekranda açıkken başka bir programda yazı yazılabilir. Arayüz thread'inde kullanılır.</summary>
internal sealed partial class GameFront : IDisposable
{
    private readonly Func<ScreenApp?> _game;
    private readonly NativeMethods.WinEventProc _callback;
    private readonly nint _hook;
    private bool _on, _elevated;
    private uint _front;

    public GameFront(Func<ScreenApp?> game)
    {
        _game = game;
        _callback = (_, _, _, _, _, _, _) => Update();
        _hook = NativeMethods.HookEvents(NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND, _callback);
    }

    /// <summary>Oyun önde mi, yönetici olarak mı çalışıyor.</summary>
    public event Action<bool, bool>? Changed;

    /// <summary>
    /// Ada açıldığından beri oynanan, yönetici olarak çalışan son oyun. Metin2'de ölçüldü: oyun öndeyken basılan tuş ne kısayol kaydından,
    /// ne ham girişten, ne de tuş durumundan normal yetkili bir programa ulaşıyor.
    /// </summary>
    public string? Elevated { get; private set; }

    public void Update()
    {
        NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out uint front);
        bool on = front != 0 && _game()?.Process == front;
        if (on == _on && (!on || front == _front))
            return;
        (_on, _front, _elevated) = (on, front, on && IsElevated(front));
        if (_elevated && _game()!.Game is { } name && name != Elevated)
        {
            Elevated = name;
            FileLog.Write("shortcut", "The game runs as administrator, so shortcuts may not reach the island");
        }
        Changed?.Invoke(on, _elevated);
    }

    private static bool IsElevated(uint process)
    {
        const uint queryLimited = 0x1000, tokenQuery = 8;
        const int tokenElevation = 20, accessDenied = 5;
        nint handle = OpenProcess(queryLimited, false, process), token = 0;
        try
        {
            if (handle == 0 || !OpenProcessToken(handle, tokenQuery, out token))
            {
                // Hile korumasının sakladığı veya başka hesapla açılan oyun adaya hiç göstermez; tuşlar da oradan gelmez.
                return Marshal.GetLastPInvokeError() == accessDenied;
            }
            return GetTokenInformation(token, tokenElevation, out int elevated, sizeof(int), out _) && elevated != 0;
        }
        finally
        {
            if (token != 0)
                CloseHandle(token);
            if (handle != 0)
                CloseHandle(handle);
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint process);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint access, out nint token);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(nint token, int kind, out int value, int size, out int needed);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    public void Dispose()
    {
        NativeMethods.UnhookWinEvent(_hook);
        GC.KeepAlive(_callback);
    }
}
