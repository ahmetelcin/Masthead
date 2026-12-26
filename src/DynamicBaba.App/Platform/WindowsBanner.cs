using System.Runtime.InteropServices;

namespace DynamicBaba.App.Platform;

/// <summary>
/// Windows'un bildirim balonunu görünmez yapar. Bildirimin kendisine ve Windows ayarlarına dokunmaz.
/// Resmî bir yolu yok: balonun penceresi hep açıktır, saydam yapılır. Bulunamazsa balon görünmeye devam eder.
/// </summary>
internal static partial class WindowsBanner
{
    private const string WindowClass = "Windows.UI.Core.CoreWindow";
    /// <summary>Pencerenin adı Windows'un dilindedir; öteki dillerde balon gizlenmez.</summary>
    private static readonly string[] Titles = ["Yeni bildirim", "New notification"];
    private const int ExtendedStyle = -20, Layered = 0x80000, ClickThrough = 0x20, UseAlpha = 2;

    private static readonly Lock Gate = new();
    private static nint _window;
    private static bool _closed;

    /// <summary>Windows pencereyi yenileyebildiği için sık sık çağrılır; zaten istenen durumdaysa bir şey yapmaz.</summary>
    public static void Set(bool hidden)
    {
        lock (Gate)
        {
            if (!_closed)
                Apply(hidden);
        }
    }

    /// <summary>Balonu geri getirir ve bir daha gizlemez. Ada kapanırken veya çökerken çağrılır.</summary>
    public static void Release()
    {
        lock (Gate)
        {
            _closed = true;
            Apply(hidden: false);
        }
    }

    public static void Reopen()
    {
        lock (Gate)
            _closed = false;
    }

    private static void Apply(bool hidden)
    {
        if (!IsWindow(_window))
            _window = Titles.Select(t => FindWindowExW(0, 0, WindowClass, t)).FirstOrDefault(h => h != 0);
        if (_window == 0)
            return;
        nint style = GetWindowLongPtrW(_window, ExtendedStyle);
        nint wanted = hidden ? style | Layered | ClickThrough : style & ~(nint)(Layered | ClickThrough);
        if (style == wanted)
            return;
        if (!hidden)
            SetLayeredWindowAttributes(_window, 0, 255, UseAlpha);
        SetWindowLongPtrW(_window, ExtendedStyle, wanted);
        if (hidden)
            SetLayeredWindowAttributes(_window, 0, 0, UseAlpha);
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint after, string className, string title);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindowLongPtrW(nint window, int index);

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowLongPtrW(nint window, int index, nint value);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
}
