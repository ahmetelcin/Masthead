using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Masthead.GHelper;

/// <summary>G-Helper'ın mod kısayolları. Ayarları G-Helper kendisi uygular.</summary>
internal static partial class GHelperShortcut
{
    private const ushort Control = 0x11, Shift = 0x10, Alt = 0x12, F5 = 0x74;
    private const uint ModControlShift = 6, ModAlt = 1, KeyUp = 2, Keyboard = 1;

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

    public static bool IsRunning()
    {
        var processes = Process.GetProcessesByName("GHelper");
        foreach (var process in processes)
            process.Dispose();
        return processes.Length > 0;
    }

    /// <summary>
    /// G-Helper çalışıyor ve kısayol kapılmış. Kimse dinlemiyorsa tuş öndeki uygulamaya giderdi
    /// (tarayıcıda sayfayı yeniler).
    /// </summary>
    public static bool IsAvailable() =>
        IsRunning() && IsTaken(ModControlShift, F5) && GHelperFile.Read() is { HasDefaultShortcut: true };

    /// <summary>Aynı koşul, modu doğrudan seçen kısayol için.</summary>
    public static bool IsAvailable(ModeKey key) =>
        IsRunning() && IsTaken(ModControlShift | ModAlt, key.Key) && GHelperFile.Read() is { HasDirectShortcuts: true };

    /// <summary>Üç mod kısayolu da dinleniyor.</summary>
    public static bool CanSelect() =>
        IsRunning() && GHelperFile.Read() is { HasDirectShortcuts: true } && ModeKeys.All.All(k => IsTaken(ModControlShift | ModAlt, k.Key));

    private static bool IsTaken(uint modifiers, uint key)
    {
        const int Probe = 1;
        if (!RegisterHotKey(0, Probe, modifiers, key))
            return true;
        _ = UnregisterHotKey(0, Probe);
        return false;
    }

    /// <summary>Sonraki mod. Yalnızca kullanıcı düğmeye basınca çağrılmalı.</summary>
    public static void Send() => Press([Control, Shift], F5);

    /// <summary>Seçilen mod. Yalnızca kullanıcı düğmeye basınca çağrılmalı.</summary>
    public static void Send(ModeKey key) => Press([Control, Shift, Alt], key.Key);

    private static unsafe void Press(ReadOnlySpan<ushort> modifiers, ushort key)
    {
        int count = (modifiers.Length + 1) * 2;
        Input* inputs = stackalloc Input[count];
        for (int i = 0; i <= modifiers.Length; i++)
        {
            ushort code = i < modifiers.Length ? modifiers[i] : key;
            // Bırakma sırası basmanın tersidir.
            inputs[i] = new Input { Type = Keyboard, Key = code };
            inputs[count - 1 - i] = new Input { Type = Keyboard, Key = code, Flags = KeyUp };
        }
        _ = SendInput((uint)count, inputs, sizeof(Input));
    }
}
