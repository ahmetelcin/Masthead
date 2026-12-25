using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DynamicBaba.App.Island;
using DynamicBaba.App.Logging;
using DynamicBaba.App.Modules;
using DynamicBaba.App.Platform;
using DynamicBaba.App.Tray;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.State;

namespace DynamicBaba.App;

public partial class App : System.Windows.Application
{
    private static readonly ContentKey Clock = new(ClockModule.ModuleId, ClockModule.ContentId);

    /// <summary>Adanın başlangıç sırası. Sürükleyerek sıralama gelince kullanıcı ayarından okunacak.</summary>
    private static readonly ContentKey[] DefaultOrder = [new(SpotifyModule.ModuleId, SpotifyModule.ContentId)];

    private Mutex? _singleInstance;
    private ModuleHost? _modules;
    private FullscreenWatcher? _fullscreen;
    private TrayIcon? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Deneme kipi: tray simgesi olmadan, sahte içeriklerle ayrı bir ada açar.
        // Ör. --test song,countdown,mixer,open; "second" ikinci monitörü, "spotify" ve "sonar" gerçek modülleri çalıştırır.
        string[]? test = e.Args is ["--test", ..] ? (e.Args.ElementAtOrDefault(1) ?? "").Split(',') : null;
        _singleInstance = new Mutex(initiallyOwned: true, test is null ? @"Local\DynamicBaba" : @"Local\DynamicBaba.Test", out bool first);
        if (!first)
        {
            Shutdown();
            return;
        }

        // Saydam pencerede WPF her kareyi ekran kartından geri okur. Bu kadar küçük bir pencerede
        // yazılımsal çizim daha ucuz: ölçümde animasyon CPU'su ~%40, özel bellek ~%70 azaldı.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

        AppDomain.CurrentDomain.UnhandledException += (_, a) =>
            FileLog.Write("app", "Beklenmeyen hata", a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) =>
        {
            FileLog.Write("app", "Gözlenmeyen görev hatası", a.Exception);
            a.SetObserved();
        };

        var state = new IslandStateMachine(new ContentOrder(DefaultOrder), idle: Clock);
        _modules = new ModuleHost(state, action => Dispatcher.BeginInvoke(action), FileLog.Write);
        state.SliderChanged += _modules.ChangeSlider;
        state.Seeked += _modules.Seek;
        state.PanelChanged += _modules.SetPanelOpen;
        var input = new IslandInput(_modules.InvokeAction, state.BeginDrag, state.MoveDrag, state.EndDrag, state.CancelDrag, state.ScrollPage);
        var window = new IslandWindow(new IslandTheme(), input,
            test?.Contains("second") == true ? NativeMethods.SecondaryMonitor : NativeMethods.PrimaryMonitor);
        _ = new IslandController(state, window);

        _modules.Start(new ClockModule());
        if (test is null || test.Contains("spotify"))
            _modules.Start(new SpotifyModule());
        if (test is null || test.Contains("sonar"))
            _modules.Start(new SonarModule());
        var testModule = new TestModule(test ?? []);
        _modules.Start(testModule);
        if (test is not null)
        {
            window.Closed += (_, _) => Shutdown();
            HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())!.AddHook(TestWheel);
            if (test.Contains("open"))
                state.TogglePinned();
            return;
        }
        _fullscreen = new FullscreenWatcher(hidden => state.SetHidden(HideReasons.Fullscreen, hidden));
        _tray = new TrayIcon(state, testModule, Shutdown);
        FileLog.Write("app", "Başladı");
    }

    /// <summary>
    /// WPF tekerleği yalnızca gerçek imleç üstündeyken dinler. Deneme kipinde aynı olay WM_APP ile de
    /// başlatılır (wParam: hareket, lParam: pencere içi konum); böylece imleç oynatılmaz.
    /// </summary>
    private static nint TestWheel(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        const int WM_APP = 0x8000;
        if (msg != WM_APP || HwndSource.FromHwnd(hwnd)?.RootVisual is not UIElement root)
            return 0;
        var target = root.InputHitTest(new Point((short)lParam, (short)(lParam >> 16))) ?? root;
        target.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, (int)wParam)
        {
            RoutedEvent = Mouse.PreviewMouseWheelEvent,
        });
        FileLog.Write("test", $"Tekerlek {wParam}: {target.GetType().Name}");
        handled = true;
        return 0;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _fullscreen?.Dispose();
        // Modüller havuzda kapanır; arayüz thread'ini beklemedikleri için burada beklemek güvenli.
        _modules?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
