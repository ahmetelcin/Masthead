using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Masthead.Keys;

/// <summary>Adanın verdiği kısayolları kaydeder, basılınca adaya haber verir. Ada kapanınca veya hiç seslenmezse kapanır.</summary>
internal sealed class Listener : NativeWindow, IDisposable
{
    private const uint NoRepeat = 0x4000, Allow = 1;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(IntPtr window, int message, IntPtr w, IntPtr l);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChangeWindowMessageFilterEx(IntPtr window, uint message, uint action, IntPtr result);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    private readonly System.Windows.Forms.Timer _check = new() { Interval = 2000 };
    private IntPtr _island;
    private Process? _process;
    private int _waited;

    public Listener()
    {
        CreateHandle(new CreateParams { Caption = KeySignal.Window });
        // Windows, yönetici olmayan programların mesajlarını geçirmez; yalnızca bu ikisine izin verilir.
        ChangeWindowMessageFilterEx(Handle, KeySignal.Hello, Allow, IntPtr.Zero);
        ChangeWindowMessageFilterEx(Handle, KeySignal.Set, Allow, IntPtr.Zero);
        _check.Tick += (_, _) =>
        {
            if (_process is null ? ++_waited >= 10 : IsClosed(_process))
                Application.ExitThread();
        };
        _check.Start();
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case KeySignal.Hello:
                Follow(m.WParam);
                return;
            case KeySignal.Set when _process is not null && (long)m.WParam is >= 1 and <= KeySignal.MostShortcuts:
                Register((int)m.WParam, (long)m.LParam);
                return;
            case KeySignal.Pressed when _island != IntPtr.Zero:
                PostMessageW(_island, KeySignal.Pressed, m.WParam, m.LParam);
                return;
        }
        base.WndProc(ref m);
    }

    private void Follow(IntPtr island)
    {
        Clear();
        _process?.Dispose();
        (_process, _island, _waited) = (null, IntPtr.Zero, 0);
        if (GetWindowThreadProcessId(island, out uint process) == 0)
            return;
        try
        {
            _process = Process.GetProcessById((int)process);
            // Başka program, yöneticinin penceresine bu yoldan mesaj göndertemesin.
            if (_process.ProcessName.Equals(KeySignal.Island, StringComparison.OrdinalIgnoreCase))
            {
                _island = island;
                return;
            }
            _process.Dispose();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            // Bu arada kapanmış.
        }
        _process = null;
    }

    private static bool IsClosed(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return true; // Açılamayan süreç ada değildir.
        }
    }

    private void Register(int id, long shortcut)
    {
        UnregisterHotKey(Handle, id);
        var (modifiers, key) = KeySignal.Unpack(shortcut);
        if (KeySignal.IsAllowed(modifiers, key))
            RegisterHotKey(Handle, id, (uint)modifiers | NoRepeat, (uint)key);
    }

    private void Clear()
    {
        for (int id = 1; id <= KeySignal.MostShortcuts; id++)
            UnregisterHotKey(Handle, id);
    }

    public void Dispose()
    {
        _check.Dispose();
        Clear();
        _process?.Dispose();
        DestroyHandle();
    }
}
