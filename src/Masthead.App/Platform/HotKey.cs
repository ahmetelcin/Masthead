using System.Runtime.InteropServices;
using System.Windows.Interop;
using Masthead.App.Logging;
using Masthead.Core.State;

namespace Masthead.App.Platform;

/// <summary>Klavye kısayolu; hangi program önde olursa olsun çalışır.</summary>
internal sealed partial class HotKey
{
    private const int Pressed = 0x0312;
    private const uint NoRepeat = 0x4000;

    private readonly nint _window;
    private readonly int _id;
    private readonly bool _register;
    private bool _registered, _paused, _inGame, _elevated, _sent, _pressed;

    /// <param name="register">Denemede <c>false</c>: açık olan asıl adanın kısayoluyla çakışmasın.</param>
    /// <param name="id">Aynı penceredeki her kısayolda farklı.</param>
    public HotKey(HwndSource window, int id, Shortcut? shortcut, bool register, Action pressed)
    {
        (_window, _id, _register, Shortcut) = (window.Handle, id, register, shortcut);
        window.AddHook((nint _, int msg, nint wParam, nint _, ref bool handled) =>
        {
            if (msg == Pressed && wParam == _id)
            {
                handled = true;
                // Yönetici olarak açılan oyunlarda tuşun gelip gelmediği günlükten anlaşılsın; bir kez yazılır.
                if (!_pressed)
                    FileLog.Write("shortcut", $"{Shortcut} pressed, in front {NativeMethods.ProcessName(NativeMethods.GetForegroundWindow())}");
                _pressed = true;
                pressed();
            }
            return 0;
        });
        Register();
    }

    /// <summary><c>null</c> ise kısayol kapalı.</summary>
    public Shortcut? Shortcut { get; private set; }

    /// <summary>Başka bir program aynı kısayolu kullanıyor.</summary>
    public bool IsTaken { get; private set; }

    /// <summary>Home gibi tek bir tuş da seçilebilir; o yalnızca oyun öndeyken çalışır.</summary>
    public bool AllowsSingle { get; init; }

    /// <summary>Yönetici olarak çalışan oyunda kısayolu adanın yerine dinleyen.</summary>
    public KeyHelper? Helper { get; init; }

    /// <summary>Kısayolun ulaşmayabileceği, yönetici olarak çalışan oyunun adı.</summary>
    public Func<string?> Unreachable { get; set; } = () => null;

    public bool Accepts(Shortcut shortcut) => shortcut.IsUsable || AllowsSingle && shortcut.IsSingle;

    public event Action? Changed;

    public void Set(Shortcut? shortcut)
    {
        Shortcut = shortcut;
        Register();
        Changed?.Invoke();
    }

    /// <summary>Oyun öne geldi veya arkada kaldı.</summary>
    /// <param name="elevated">Oyun yönetici olarak çalışıyor; Windows onun önündeyken basılan tuşu adaya vermez.</param>
    public void SetInGame(bool on, bool elevated)
    {
        (_inGame, _elevated) = (on, elevated);
        if (Shortcut is { IsSingle: true } || elevated || _sent)
            Register();
    }

    /// <summary>Yardımcı açıldı.</summary>
    public void Refresh() => Register();

    /// <summary>Yeni kısayol beklenirken eskisi çalışmasın, tuşlar ayarlara gelsin.</summary>
    public void Pause(bool paused)
    {
        if (_paused == paused)
            return;
        _paused = paused;
        Register();
    }

    private void Register()
    {
        if (_registered)
            UnregisterHotKey(_window, _id);
        if (_sent)
            Helper?.Set(_id, null);
        _registered = _sent = IsTaken = false;
        if (Shortcut is not { } shortcut || _paused || !_register || shortcut.IsSingle && !_inGame)
            return;
        if (_elevated && Helper is { IsReady: true })
        {
            Helper.Set(_id, shortcut);
            _sent = true;
            return;
        }
        _registered = RegisterHotKey(_window, _id, (uint)shortcut.Modifiers | NoRepeat, (uint)shortcut.Key);
        IsTaken = !_registered;
        if (IsTaken)
            FileLog.Write("shortcut", $"Another program uses {shortcut}");
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint window, int id);
}
