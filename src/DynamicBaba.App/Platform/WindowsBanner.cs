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
        if (_window != 0)
            WindowFade.Set(_window, hidden);
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint after, string className, string title);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindow(nint window);
}
