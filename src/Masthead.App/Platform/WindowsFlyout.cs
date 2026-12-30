using System.Runtime.InteropServices;
using System.Windows.Threading;
using Masthead.App.Logging;
using Masthead.Core.Display;

namespace Masthead.App.Platform;

/// <summary>
/// Windows'un ses ve parlaklık göstergesini görünmez yapar; yerini ada tutar. Resmî bir yolu yok: göstergenin
/// penceresi bulunup saydam yapılır. Bulunamazsa Windows'unki görünmeye devam eder. Arayüz thread'inde kullanılır.
/// </summary>
internal sealed partial class WindowsFlyout : IDisposable
{
    private const string WindowClass = "XamlExplorerHostIslandWindow";
    private const uint EventShow = 0x8002;

    /// <summary>Gösterge açıldıktan hemen sonra asıl boyutunu alır.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(40);
    /// <summary>Pencere ilk göstergeyle oluşur, Explorer yeniden başlarsa değişir.</summary>
    private static readonly TimeSpan SearchTime = TimeSpan.FromSeconds(2);

    private readonly Lock _gate = new();
    private readonly NativeMethods.WinEventProc _callback;
    private readonly DispatcherTimer _settle = new() { Interval = SettleTime }, _search = new() { Interval = SearchTime };
    private nint _window, _visibilityHook, _locationHook;
    private bool _hide, _closed;

    public WindowsFlyout()
    {
        _callback = OnEvent;
        _settle.Tick += (_, _) => { _settle.Stop(); Apply(); };
        _search.Tick += (_, _) => Find();
        _search.Start();
        Find();
    }

    /// <param name="hide">Ses ve parlaklığı ada gösterebiliyor.</param>
    public void Set(bool hide)
    {
        if (_hide == hide)
            return;
        _hide = hide;
        Apply();
    }

    /// <summary>Göstergeyi geri getirir ve bir daha gizlemez. Çökerken başka thread'den de çağrılır.</summary>
    public void Release()
    {
        lock (_gate)
        {
            _closed = true;
            if (IsWindow(_window))
                WindowFade.Set(_window, hidden: false);
        }
    }

    public void Dispose()
    {
        _settle.Stop();
        _search.Stop();
        Release();
        Unhook();
        GC.KeepAlive(_callback);
    }

    private void Find()
    {
        if (IsWindow(_window))
            return;
        Unhook();
        _window = FindWindow();
        if (_window == 0)
            return;
        uint thread = NativeMethods.GetWindowThreadProcessId(_window, out uint process);
        if (thread != 0 && process != 0)
        {
            _visibilityHook = NativeMethods.HookEvents(EventShow, NativeMethods.EVENT_OBJECT_HIDE, _callback, process, thread);
            _locationHook = NativeMethods.HookEvents(NativeMethods.EVENT_OBJECT_LOCATIONCHANGE, NativeMethods.EVENT_OBJECT_LOCATIONCHANGE, _callback, process, thread);
        }
        Apply();
    }

    /// <summary>Kapanmış bir adanın gizlediği göstergeyi geri getirir.</summary>
    public static void Show()
    {
        if (FindWindow() is not 0 and var window)
            WindowFade.Set(window, hidden: false);
    }

    private static nint FindWindow()
    {
        for (nint h = FindWindowExW(0, 0, WindowClass, null); h != 0; h = FindWindowExW(0, h, WindowClass, null))
        {
            // Görev görünümü ve pencere yerleştirme de aynı sınıfı kullanır; odak almayan tek pencere göstergedir.
            if ((NativeMethods.GetWindowLongPtr(h, NativeMethods.GWL_EXSTYLE) & NativeMethods.WS_EX_NOACTIVATE) != 0)
                return h;
        }
        return 0;
    }

    private void OnEvent(nint hook, uint evt, nint hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (hwnd != _window || objectId != NativeMethods.OBJID_WINDOW)
            return;
        _settle.Stop();
        _settle.Start();
    }

    private void Apply()
    {
        lock (_gate)
        {
            if (_closed || !IsWindow(_window))
                return;
            // Kapalıyken baştan saydamdır ki açılırken bir an görünmesin; başka bir uyarıysa hemen geri gelir.
            bool other = false;
            if (_hide && NativeMethods.IsWindowVisible(_window) && NativeMethods.GetWindowRect(_window, out var rect))
            {
                double scale = GetDpiForWindow(_window) / 96.0;
                other = !FlyoutRule.IsLevel(rect, scale);
                if (other)
                    FileLog.Write("flyout", $"Windows flyout wasn't hidden: {rect}, scale {scale}");
            }
            WindowFade.Set(_window, _hide && !other);
        }
    }

    private void Unhook()
    {
        foreach (nint hook in new[] { _visibilityHook, _locationHook })
        {
            if (hook != 0)
                NativeMethods.UnhookWinEvent(hook);
        }
        _visibilityHook = _locationHook = 0;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint after, string className, string? title);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);
}
