using System.Windows;
using DynamicBaba.App.Island;
using DynamicBaba.App.Logging;
using DynamicBaba.App.Modules;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.State;

namespace DynamicBaba.App;

public partial class App : Application
{
    /// <summary>Adanın başlangıç sırası. Sürükleyerek sıralama gelince kullanıcı ayarından okunacak.</summary>
    private static readonly ContentKey[] DefaultOrder = [new(ClockModule.ModuleId, ClockModule.ContentId)];

    private Mutex? _singleInstance;
    private ModuleHost? _modules;
    private FullscreenWatcher? _fullscreen;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _singleInstance = new Mutex(initiallyOwned: true, @"Local\DynamicBaba", out bool first);
        if (!first)
        {
            Shutdown();
            return;
        }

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
        _modules.Start(new TestModule());
        _fullscreen = new FullscreenWatcher(hidden => state.SetHidden(HideReasons.Fullscreen, hidden));
        FileLog.Write("app", "Başladı");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _fullscreen?.Dispose();
        // Modüller havuzda kapanır; arayüz thread'ini beklemedikleri için burada beklemek güvenli.
        _modules?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
