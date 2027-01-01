using System.Globalization;

namespace Masthead.Core.State;

[Flags]
public enum ShortcutModifiers { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

/// <summary>Her programdayken çalışan klavye kısayolu.</summary>
/// <param name="Modifiers">Değerler Windows'un kısayol kaydındakilerle aynıdır.</param>
/// <param name="Key">Windows'un sanal tuş kodu.</param>
public sealed record Shortcut(ShortcutModifiers Modifiers, int Key)
{
    public static Shortcut Default { get; } = new(ShortcutModifiers.Ctrl | ShortcutModifiers.Alt, 'J');

    /// <summary>Yazılış sırasıyla.</summary>
    private static readonly ShortcutModifiers[] Written = [ShortcutModifiers.Win, ShortcutModifiers.Ctrl, ShortcutModifiers.Alt, ShortcutModifiers.Shift];

    private static readonly (string Name, int Key)[] Named =
    [
        ("Space", 0x20), ("PageUp", 0x21), ("PageDown", 0x22), ("End", 0x23), ("Home", 0x24), ("Left", 0x25), ("Up", 0x26),
        ("Right", 0x27), ("Down", 0x28), ("Insert", 0x2D), ("Delete", 0x2E),
        .. Enumerable.Range('0', 10).Concat(Enumerable.Range('A', 26)).Select(k => (((char)k).ToString(), k)),
        .. Enumerable.Range(1, 24).Select(n => ("F" + n.ToString(CultureInfo.InvariantCulture), 0x6F + n)),
    ];

    /// <summary>Tek başına veya yalnızca Shift ile basılan tuş yazı yazmayı bozardı.</summary>
    public bool IsUsable => (Modifiers & ~ShortcutModifiers.Shift) != 0 && Named.Any(n => n.Key == Key);

    /// <summary>
    /// Tek başına (veya Shift ile) basılan, oyunların hareket için kullanmadığı bir tuş: Home, End, PageUp, PageDown, Insert, Delete ve F tuşları.
    /// Yalnızca oyun öndeyken kısayol olabilir.
    /// </summary>
    public bool IsSingle => (Modifiers & ~ShortcutModifiers.Shift) == 0 && Key is (>= 0x21 and <= 0x24) or 0x2D or 0x2E or (>= 0x70 and <= 0x87);

    public override string ToString() => string.Join(" + ",
        Written.Where(m => Modifiers.HasFlag(m)).Select(m => m.ToString())
            .Append(Named.FirstOrDefault(n => n.Key == Key).Name ?? "?"));

    /// <param name="single">Tek başına basılan tuş da olur.</param>
    /// <returns>Yazılış tanınmıyorsa <c>null</c>.</returns>
    public static Shortcut? Parse(string text, bool single = false)
    {
        var modifiers = ShortcutModifiers.None;
        string[] parts = text.Split('+', StringSplitOptions.TrimEntries);
        foreach (string part in parts[..^1])
        {
            var modifier = Written.FirstOrDefault(m => m.ToString().Equals(part, StringComparison.OrdinalIgnoreCase));
            if (modifier == ShortcutModifiers.None)
                return null;
            modifiers |= modifier;
        }
        int key = Named.FirstOrDefault(n => n.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)).Key;
        var shortcut = new Shortcut(modifiers, key);
        return shortcut.IsUsable || single && shortcut.IsSingle ? shortcut : null;
    }
}
