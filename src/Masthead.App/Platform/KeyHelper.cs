using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Threading;
using Masthead.App.Logging;
using Masthead.Core.State;
using Masthead.Keys;
using Microsoft.Win32;

namespace Masthead.App.Platform;

/// <summary>
/// İsteyenin kurduğu tuş yardımcısının ada tarafı. Yönetici olarak çalışan bir oyun öndeyken Windows tuşları adaya vermez; yardımcı da yönetici
/// olduğu için alır ve adaya söyler. Ada ve eklentiler normal yetkide kalır. Arayüz thread'inde kullanılır.
/// </summary>
internal sealed partial class KeyHelper
{
    private const int MostTries = 40;
    private const uint AbortIfHung = 2;

    private readonly nint _island;
    private readonly DispatcherTimer _search = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private nint _window;
    private int _tries;

    /// <param name="island">Basışların geleceği pencere.</param>
    public KeyHelper(nint island)
    {
        _island = island;
        _search.Tick += (_, _) => Search();
    }

    public static bool IsInstalled
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(KeySignal.Entry);
            return key is not null;
        }
    }

    public bool IsReady => _window != 0 && NativeMethods.IsWindow(_window);

    /// <summary>Yardımcı açıldı.</summary>
    public event Action? Ready;

    /// <summary>Kuruluysa ve çalışmıyorsa başlatır.</summary>
    public void Start()
    {
        if (IsReady || _search.IsEnabled || !IsInstalled)
            return;
        Run(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), $"/run /tn \"{KeySignal.Name}\"")?.Dispose();
        _tries = 0;
        _search.Start();
    }

    private void Search()
    {
        _window = NativeMethods.FindWindowEx(0, 0, null, KeySignal.Window);
        if (_window != 0)
        {
            _search.Stop();
            PostMessageW(_window, KeySignal.Hello, _island, 0);
            FileLog.Write("shortcut", "The key helper is running");
            Ready?.Invoke();
        }
        else if (++_tries >= MostTries)
        {
            _search.Stop();
            FileLog.Write("shortcut", "The key helper didn't start");
        }
    }

    /// <summary>Yardımcı işini bitirene kadar bekler: bırakmadan ada aynı kısayolu kaydedemezdi.</summary>
    /// <param name="shortcut"><c>null</c> ise bırakılır.</param>
    public void Set(int id, Shortcut? shortcut)
    {
        if (IsReady)
            SendMessageTimeoutW(_window, KeySignal.Set, id, shortcut is null ? 0 : KeySignal.Pack((int)shortcut.Modifiers, shortcut.Key), AbortIfHung, 300, out _);
    }

    /// <summary>Windows yönetici onayı ister.</summary>
    /// <returns>Kuruldu veya kaldırıldı; kullanıcı vazgeçtiyse de <c>false</c>.</returns>
    public async Task<bool> InstallAsync(bool install)
    {
        string program = Path.Combine(AppContext.BaseDirectory, "keys", "MastheadKeys.exe");
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Run(program, install ? $"install {identity.User}" : "uninstall", shell: true);
        if (process is null)
            return false;
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            FileLog.Write("shortcut", $"The key helper's setup failed: {process.ExitCode}");
        _window = 0;
        return process.ExitCode == 0;
    }

    private static Process? Run(string program, string arguments, bool shell = false)
    {
        try
        {
            return Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = shell, CreateNoWindow = true });
        }
        catch (Win32Exception)
        {
            return null; // Kullanıcı vazgeçti veya başlatılamadı.
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint window, int message, nint w, nint l);

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageTimeoutW(nint window, int message, nint w, nint l, uint flags, uint wait, out nint result);
}
