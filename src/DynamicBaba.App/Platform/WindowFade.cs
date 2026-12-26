using System.Runtime.InteropServices;

namespace DynamicBaba.App.Platform;

/// <summary>Windows'un bir penceresini kapatmadan görünmez yapar: saydam olur, tıklamalar altına geçer.</summary>
internal static partial class WindowFade
{
    private const int ExtendedStyle = -20, Layered = 0x80000, ClickThrough = 0x20, UseAlpha = 2;

    /// <summary>Zaten istenen durumdaysa bir şey yapmaz.</summary>
    public static void Set(nint window, bool hidden)
    {
        nint style = GetWindowLongPtrW(window, ExtendedStyle);
        nint wanted = hidden ? style | Layered | ClickThrough : style & ~(nint)(Layered | ClickThrough);
        if (style == wanted)
            return;
        if (!hidden)
            SetLayeredWindowAttributes(window, 0, 255, UseAlpha);
        SetWindowLongPtrW(window, ExtendedStyle, wanted);
        if (hidden)
            SetLayeredWindowAttributes(window, 0, 0, UseAlpha);
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetWindowLongPtrW(nint window, int index);

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowLongPtrW(nint window, int index, nint value);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
}
