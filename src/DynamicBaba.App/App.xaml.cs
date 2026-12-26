using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DynamicBaba.App.Island;
using DynamicBaba.App.Logging;
using DynamicBaba.App.Modules;
using DynamicBaba.App.Platform;
using DynamicBaba.App.Tray;
using DynamicBaba.Core.Asus;
using DynamicBaba.Core.Audio;
using DynamicBaba.Core.Bluetooth;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Display;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.Notifications;
using DynamicBaba.Core.Power;
using DynamicBaba.Core.Sonar;
using DynamicBaba.Core.State;

namespace DynamicBaba.App;

public partial class App : System.Windows.Application
{
    private static readonly ContentKey Clock = new(ClockModule.ModuleId, ClockModule.ContentId);

    /// <summary>Kullanıcı hiç sıralamadıysa. Listede olmayan içerikler sona eklenir.</summary>
    private static readonly ContentKey[] DefaultOrder =
    [
        new(MediaModule.ModuleId, MediaModule.ContentId),
        Clock,
        new(NotificationModule.ModuleId, NoticeContent.InboxId),
        new(SonarModule.ModuleId, SonarContent.ContentId),
        new(SonarModule.ModuleId, SonarContent.PresetsId),
        new(VolumeModule.ModuleId, VolumeContent.ContentId),
        new(BatteryModule.ModuleId, BatteryContent.ContentId),
        new(GHelperModule.ModuleId, AsusContent.ContentId),
        new(BluetoothModule.ModuleId, BluetoothContent.ContentId),
    ];

    private static ModuleChoice[] Modules(Func<bool> wantsLyrics, NoticeOptions notices, string? noticeApp) =>
    [
        new(ClockModule.ModuleId, "Saat", () => new ClockModule()),
        new(MediaModule.ModuleId, "Müzik", () => new MediaModule(wantsLyrics)),
        new(NotificationModule.ModuleId, "Bildirimler", () => new NotificationModule(notices, noticeApp)),
        new(SonarModule.ModuleId, "SteelSeries Sonar", () => new SonarModule()),
        new(BatteryModule.ModuleId, "Pil", () => new BatteryModule()),
        new(VolumeModule.ModuleId, "Ses", () => new VolumeModule()),
        new(AppVolumeModule.ModuleId, "Uygulama sesleri", () => new AppVolumeModule()),
        new(GHelperModule.ModuleId, "G-Helper", () => new GHelperModule()),
        new(BluetoothModule.ModuleId, "Bluetooth", () => new BluetoothModule()),
    ];

    private Mutex? _singleInstance;
    private IslandStateMachine? _state;
    private ModuleHost? _modules;
    private FullscreenWatcher? _fullscreen;
    private TrayIcon? _tray;
    private Action? _save;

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

        // Deneme kipi kullanıcının ayarlarına dokunmaz; "settings=dosya" verilirse onu kullanır.
        string? Option(string name) => test?.FirstOrDefault(t => t.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
        string? path = test is null ? SettingsFile.DefaultPath : Option("settings=");
        var file = path is null ? null : new SettingsFile(path);
        var settings = file?.Load() ?? IslandSettings.Empty;
        var state = _state = new IslandStateMachine(new ContentOrder(settings.Order.Concat(DefaultOrder)), idle: Clock, page: settings.Page,
            layouts: settings.Closed, lyrics: settings.Lyrics);
        _modules = new ModuleHost(state, action => Dispatcher.BeginInvoke(action), FileLog.Write);
        state.SliderChanged += _modules.ChangeSlider;
        state.Seeked += _modules.Seek;
        state.PanelChanged += _modules.SetPanelOpen;
        state.LayoutsChanged += SendSlots;
        SendSlots();
        var input = new IslandInput(_modules.InvokeAction, state.BeginDrag, state.MoveDrag, state.EndDrag, state.CancelDrag,
            state.ScrollPage, state.MovePage, _modules.SubmitReply, state.SetTyping, state.OpenMenu);
        var window = new IslandWindow(new IslandTheme(), input,
            test?.Contains("second") == true ? NativeMethods.SecondaryMonitor : NativeMethods.PrimaryMonitor);
        _ = new IslandController(state, window);

        var notices = new NoticeOptions(settings.Notices ?? NoticeSettings.Default);
        // "noticeapp=kimlik": denemede kullanıcının gerçek bildirimleri görünmez ve silinemez.
        var choices = Modules(() => state.Lyrics.Mode != LyricsMode.Off, notices, Option("noticeapp="));
        var switches = new ModuleSwitches(_modules,
            test is null ? choices : [.. choices.Where(m => m.Id == ClockModule.ModuleId || test.Contains(m.Id))], settings.DisabledModules);
        if (file is not null)
        {
            _save = () => file.Save(new IslandSettings(state.Order, state.LastPage, switches.Disabled, state.Layouts, state.Lyrics, notices.Settings));
            notices.Changed += _save;
            state.LyricsChanged += _save;
            state.LayoutsChanged += _save;
            switches.Changed += _save;
            // Sayfa ve sıra panel açıkken sık değişebilir; kapanınca bir kez yazılır.
            state.PanelChanged += open => { if (!open) _save(); };
        }
        switches.StartEnabled();
        var testModule = new TestModule(test ?? []);
        _modules.Start(testModule);
        if (test is not null)
        {
            window.Closed += (_, _) => Shutdown();
            var source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())!;
            source.AddHook(TestWheel);
            source.AddHook((nint _, int msg, nint _, nint _, ref bool _) =>
            {
                if (msg == 0x8000 + 7)
                    window.FocusReply();
                return 0;
            });
            source.AddHook((nint _, int msg, nint wParam, nint lParam, ref bool handled) => TestCommand(msg, wParam, lParam, state, switches, testModule, _modules));
            if (test.Contains("covered"))
                _fullscreen = Watch(state);
            if (test.Contains("open"))
                state.TogglePinned();
            return;
        }
        _fullscreen = Watch(state);
        _tray = new TrayIcon(state, switches, notices, testModule, Shutdown);
        FileLog.Write("app", "Başladı");
    }

    private static FullscreenWatcher Watch(IslandStateMachine state) =>
        new(hidden => state.SetHidden(HideReasons.Fullscreen, hidden),
            // Sözün durabileceği bant: üst orta, kapalı adanın altı ve iki yanı.
            (bounds, scale) => IslandPlacement.TopCenter(bounds, scale, 700, 76), state.SetCovered);

    /// <summary>Modüller, kapalı adada görünmeyen bilgi için boşuna çalışmasın.</summary>
    private void SendSlots() => _modules!.SetSlots([.. _state!.Layouts.Idle.All.Concat(_state.Layouts.Music.All).Distinct()]);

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

    /// <summary>WM_APP + 1: sayfayı taşı (wParam adım), + 2: modülü aç/kapat (wParam sıra), + 3: paneli aç/kapat, + 4: bildirim, + 5: satırın üstünde dur (wParam sıra), + 6: ses göstergesi (wParam yüzde), + 7: yanıt kutusuna tıkla.</summary>
    private static nint TestCommand(int msg, nint wParam, nint lParam, IslandStateMachine state, ModuleSwitches switches, TestModule test, ModuleHost modules)
    {
        switch (msg - 0x8000)
        {
            case 1:
                state.MovePage((int)wParam);
                break;
            case 2 when wParam >= 0 && wParam < switches.Choices.Count:
                string id = switches.Choices[(int)wParam].Id;
                switches.Set(id, !switches.IsOn(id));
                break;
            case 3:
                state.TogglePinned();
                break;
            case 4:
                test.SendNotification();
                break;
            case 6:
                test.SendLevel(wParam / 100.0);
                break;
            case 5 when (state.Current.Menu?.Page ?? state.Current.Page) is { Content.Rows: { } rows } page && wParam >= 0 && wParam < rows.Count && rows[(int)wParam].Peek is { } peek:
                modules.InvokeAction(page.Key, peek);
                break;
        }
        return 0;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _save?.Invoke();
        _tray?.Dispose();
        _fullscreen?.Dispose();
        // Modüller havuzda kapanır; arayüz thread'ini beklemedikleri için burada beklemek güvenli.
        _modules?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
