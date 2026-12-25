using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DynamicBaba.App.Platform;

/// <summary>G-Helper'ın "sonraki mod" kısayolu (Ctrl+Shift+F5). Ayarları G-Helper kendisi uygular.</summary>
internal static partial class GHelperShortcut
{
    private const ushort Control = 0x11, Shift = 0x10, F5 = 0x74;
    private const uint ModControlShift = 6, KeyUp = 2, Keyboard = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        private uint _padding;
        public ushort Key, Scan;
        public uint Flags, Time;
        public nint Extra;
        private long _unionRest; // Birleşimin en büyük üyesi fare girdisidir.
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    private static partial int UnregisterHotKey(nint window, int id);

    [LibraryImport("user32.dll")]
    private static unsafe partial uint SendInput(uint count, Input* inputs, int size);

    /// <summary>
    /// G-Helper çalışıyor ve kısayol kapılmış. Kimse dinlemiyorsa tuş öndeki uygulamaya giderdi
    /// (tarayıcıda sayfayı yeniler).
    /// </summary>
    public static bool IsAvailable()
    {
        var processes = Process.GetProcessesByName("GHelper");
        foreach (var process in processes)
            process.Dispose();
        if (processes.Length == 0 || !RegisterHotKeyIsTaken())
            return false;
        return GHelperFile.Read() is { HasDefaultShortcut: true };
    }

    private static bool RegisterHotKeyIsTaken()
    {
        const int Probe = 1;
        if (!RegisterHotKey(0, Probe, ModControlShift, F5))
            return true;
        _ = UnregisterHotKey(0, Probe);
        return false;
    }

    /// <summary>Yalnızca kullanıcı düğmeye basınca çağrılmalı.</summary>
    public static unsafe void Send()
    {
        ReadOnlySpan<(ushort Key, uint Flags)> keys = [(Control, 0), (Shift, 0), (F5, 0), (F5, KeyUp), (Shift, KeyUp), (Control, KeyUp)];
        Input* inputs = stackalloc Input[keys.Length];
        for (int i = 0; i < keys.Length; i++)
            inputs[i] = new Input { Type = Keyboard, Key = keys[i].Key, Flags = keys[i].Flags };
        _ = SendInput((uint)keys.Length, inputs, sizeof(Input));
    }
}
