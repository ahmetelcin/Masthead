using System.Windows;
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
    /// <summary>Adanın başlangıç sırası. Sürükleyerek sıralama gelince kullanıcı ayarından okunacak.</summary>
    private static readonly ContentKey[] DefaultOrder = [new(ClockModule.ModuleId, ClockModule.ContentId)];

    private Mutex? _singleInstance;
    private ModuleHost? _modules;
    private FullscreenWatcher? _fullscreen;
    private TrayIcon? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _singleInstance = new Mutex(initiallyOwned: true, @"Local\DynamicBaba", out bool first);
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

        var state = new IslandStateMachine(new ContentOrder(DefaultOrder));
        var window = new IslandWindow();
        _ = new IslandController(state, window);

        _modules = new ModuleHost(state, action => Dispatcher.BeginInvoke(action), FileLog.Write);
        window.ActionInvoked += _modules.InvokeAction;
        _modules.Start(new ClockModule());
        var test = new TestModule();
        _modules.Start(test);
        _fullscreen = new FullscreenWatcher(hidden => state.SetHidden(HideReasons.Fullscreen, hidden));
        _tray = new TrayIcon(state, test, Shutdown);
        FileLog.Write("app", "Başladı");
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
