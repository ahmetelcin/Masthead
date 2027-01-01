using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Masthead.App.Island;
using Masthead.App.Logging;
using Masthead.App.Modules;
using Masthead.App.Platform;
using Masthead.App.Settings;
using Masthead.App.Store;
using Masthead.App.Tray;
using Masthead.App.Updates;
using Masthead.Core.Audio;
using Masthead.Core.Apps;
using Masthead.Core.Bluetooth;
using Masthead.Core.Content;
using Masthead.Core.Clipboard;
using Masthead.Core.Calendar;
using Masthead.Core.Controls;
using Masthead.Core.Diagnostics;
using Masthead.Core.Display;
using Masthead.Core.Indicators;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Masthead.Core.Notifications;
using Masthead.Core.Plugins;
using Masthead.Core.Power;
using Masthead.Core.Privacy;
using Masthead.Core.Setup;
using Masthead.Core.Shelf;
using Masthead.Core.State;
using Masthead.Core.Store;
using Masthead.Core.Timers;
using Masthead.Core.Todos;
using Masthead.Core.Updates;
using Masthead.Core.Weather;

namespace Masthead.App;

public partial class App : System.Windows.Application
{
    private static ModuleChoice[] Modules(Func<bool> wantsLyrics, NoticeOptions notices, string? noticeApp, string? timerFile, string? todoFile, Microphones microphones, GameModeSwitch game, Action closePanel, FileDrops drops, Func<CalendarModule> calendar, Func<WeatherModule> weather, ClipOptions clips, PinOptions pins) =>
    [
        new(ClockModule.ModuleId, Texts.Get("page.clock"), () => new ClockModule()),
        new(MediaModule.ModuleId, Texts.Get("page.music"), () => new MediaModule(wantsLyrics)),
        new(NotificationModule.ModuleId, Texts.Get("page.notifications"), () => new NotificationModule(notices, noticeApp)),
        new(TimerContent.ModuleId, Texts.Get("page.timer"), () => new TimerModule(timerFile)),
        new(TodoContent.ModuleId, Texts.Get("page.todo"), () => new TodoModule(todoFile)),
        new(BatteryModule.ModuleId, Texts.Get("page.battery"), () => new BatteryModule()),
        new(VolumeModule.ModuleId, Texts.Get("page.volume"), () => new VolumeModule()),
        new(AppVolumeModule.ModuleId, Texts.Get("page.appVolume"), () => new AppVolumeModule()),
        new(BluetoothModule.ModuleId, "Bluetooth", () => new BluetoothModule()),
        new(PrivacyContent.ModuleId, Texts.Get("page.sensors"), () => new PrivacyModule(microphones)),
        new(IndicatorContent.ModuleId, Texts.Get("page.indicators"), () => new IndicatorModule()),
        new(ControlsContent.ModuleId, Texts.Get("page.controls"), () => new ControlsModule(microphones, game, closePanel)),
        new(ShelfContent.ModuleId, Texts.Get("page.shelf"), () => new ShelfModule(drops)),
        new(AppContent.ModuleId, Texts.Get("page.apps"), () => new AppsModule(pins, closePanel)),
        new(CalendarContent.ModuleId, Texts.Get("page.calendar"), calendar),
        new(WeatherContent.ModuleId, Texts.Get("page.weather"), weather, StartsOff: true),
        new(ClipContent.ModuleId, Texts.Get("page.clipboard"), () => new ClipboardModule(clips), StartsOff: true),
    ];

    /// <summary>Tanıtım dosyalarını okur; DLL'ler ancak açık olan eklentiler başlarken yüklenir.</summary>
    private static (PluginList Plugins, HashSet<string> Taken) Plugins(string root)
    {
        // Kimlikler yerleşik modüllerinkiyle karışmasın diye onların tamamı ayrılır.
        var taken = Modules(() => false, new NoticeOptions(NoticeSettings.Default), null, null, null, new Microphones(null), new GameModeSwitch(() => { }), () => { }, new FileDrops(), () => throw new InvalidOperationException(), () => throw new InvalidOperationException(), new ClipOptions(ClipSettings.Default), new PinOptions([])).Select(m => m.Id).Append(TestModule.ModuleId).ToHashSet(StringComparer.Ordinal);
        var found = PluginLoader.Scan(root, taken);
        foreach (var bad in found.Where(p => p.Error is not null))
            FileLog.Write("plugins", $"{bad.Folder} can't be used: {bad.Error}");
        var plugins = new PluginList(root, found);
        foreach (var plugin in plugins.Usable)
            PageList.Add(plugin);
        return (plugins, taken);
    }

    /// <summary>Süreç bitene kadar tutulur: kurulum programı buna bakarak bekler.</summary>
    private Mutex? _singleInstance;
    private QuitSignal? _quitSignal;
    private IslandStateMachine? _state;
    private ModuleHost? _modules;
    private Func<SettingsWindow>? _settings;
    private SettingsWindow? _settingsWindow;
    private IslandScreens? _screens;
    private Overlays? _overlays;
    private WindowsFlyout? _flyout;
    private GameFront? _gameFront;
    private Guard? _guard;
    private TrayIcon? _tray;
    private Action? _save;
    private Updater? _updater;
    private SetupFlow? _setup;
    private bool _quitting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is [ResetArgument, ..])
        {
            WindowsReset.Run(e.Args.ElementAtOrDefault(1));
            Shutdown();
            return;
        }
        WaitForPrevious(e.Args);
        // Deneme kipi: tray simgesi olmadan, sahte içeriklerle ayrı bir ada açar.
        // Ör. --test song,countdown,mixer,open; "second" ikinci monitörü, "spotify" ve "sonar" gerçek modülleri çalıştırır.
        string[]? test = e.Args is ["--test", ..] ? (e.Args.ElementAtOrDefault(1) ?? "").Split(',') : null;
        string? Option(string name) => test?.FirstOrDefault(t => t.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
        // "copy=ad": eklentileri yan yana ölçmek için aynı anda birden çok deneme açılabilir.
        string signal = test is null ? @"Local\Masthead" : @"Local\Masthead.Test" + Option("copy=");
        _singleInstance = new Mutex(initiallyOwned: true, signal, out bool first);
        if (!first)
        {
            Shutdown();
            return;
        }

        _quitSignal = new QuitSignal(signal + ".Quit", () => Dispatcher.BeginInvoke(Quit));

        // Saydam pencerede WPF her kareyi ekran kartından geri okur. Bu kadar küçük bir pencerede
        // yazılımsal çizim daha ucuz: ölçümde animasyon CPU'su ~%40, özel bellek ~%70 azaldı.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

        // Deneme kipi kullanıcının ayarlarına dokunmaz; "settings=dosya" verilirse onu kullanır.
        var crash = new CrashFile(test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "crash.txt") : Option("crashfile="));
        AppDomain.CurrentDomain.UnhandledException += (_, a) =>
        {
            if (a.ExceptionObject is Exception error)
                crash.Write(error);
            WindowsBanner.Release();
            _flyout?.Release();
            WindowsTones.Release();
            FileLog.Write("app", "Unexpected error", a.ExceptionObject as Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, a) =>
        {
            FileLog.Write("app", "Unobserved task error", a.Exception);
            a.SetObserved();
        };

        string? path = test is null ? SettingsFile.DefaultPath : Option("settings=");
        var file = path is null ? null : new SettingsFile(path);
        // Dosya yoksa ilk açılıştır.
        var settings = file is null ? IslandSettings.Empty : file.Load() ?? SetupFlow.FirstRun(NotificationModule.ModuleId);
        var setup = _setup = new SetupFlow(settings.SetupPending) { Greeted = e.Args.Contains(RestartArgument) };
        // Modül adları dahil bütün metinlerden önce.
        Language.Use(settings.Language, CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture);
        var language = new LanguageOption(settings.Language, () => Restart(e.Args));
        // "tonefile=dosya" verilmeyen denemede Windows'un seslerine dokunulmaz.
        string? tones = test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "windows-tones.json") : Option("tonefile=");
        WindowsTones.Start(tones);
        if (test is null || test.Contains("guard"))
            _guard = new Guard(signal, tones, windows: test is null);
        // "plugins=klasör": denemede kullanıcının eklentileri çalışmaz.
        string? pluginFolder = test is null ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Masthead", "plugins") : Option("plugins=");
        pluginFolder ??= Path.Combine(Path.GetTempPath(), "Masthead.Test", "plugins"); // Hiç oluşmaz.
        // Bekleyen güncelleme ve kaldırmalar, eklentiler okunmadan uygulanır.
        PluginTrust? trusted = null;
        Action<string> addPlugin = _ => { }, removePlugin = _ => { };
        StoreAccount? account = null;
        // "storehost=adres" ve "storekey=anahtar": denemede mağaza ve hesap sahte sunucudadır.
        string? storeHost = Option("storehost=");
        var store = new PluginStore(test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "store.json") : Option("storefile="),
            new PluginFolder(pluginFolder, pluginFolder + "-waiting"), Updater.AppVersion, test is null ? null : storeHost ?? "http://127.0.0.1:9", Option("storekey=") ?? "")
        {
            Approve = (id, hash) => trusted!.Approve(id, hash),
            Added = id => addPlugin(id),
            Removing = id => removePlugin(id),
            Counted = async id =>
            {
                try
                {
                    await account!.CallAsync("store_count", new { plugin_id = id });
                }
                catch (StoreException)
                {
                    // Sayı eksik kalır, kurulum etkilenmez.
                }
            },
        };
        var updatedPlugins = store.Start();
        var (plugins, taken) = Plugins(pluginFolder);
        var state = _state = new IslandStateMachine(new ContentOrder(settings.Order.Concat(PageList.Known.Select(p => p.Key))), idle: PageList.Clock, page: settings.Page,
            layouts: settings.Closed, lyrics: settings.Lyrics, choices: settings.Pages, homes: settings.Homes);
        var pluginOptions = new PluginOptions(settings.PluginOptionsOff, settings.PluginOptionsOn, settings.PluginChoices, settings.OverlayPlaces);
        foreach (var plugin in plugins.Usable)
            pluginOptions.Learn(plugin);
        _modules = new ModuleHost(state, action => Dispatcher.BeginInvoke(action), FileLog.Write) { Settings = pluginOptions.IsOn, Choices = pluginOptions.Choice, InGame = () => GameMode.Active, GameProcess = () => GameMode.Process, ScalerProcess = () => GameMode.Scaler };
        state.SliderChanged += _modules.ChangeSlider;
        state.Seeked += _modules.Seek;
        state.PanelChanged += _modules.SetPanelOpen;
        state.LayoutsChanged += SendSlots;
        SendSlots();
        // Bunlar bir modülün sorusu değildir; düğmelerine adanın kendisi bakar. (içerik, düğme)
        var answers = new Dictionary<string, Action<string, string>>(StringComparer.Ordinal);
        var input = new IslandInput((key, action) =>
            {
                if (answers.TryGetValue(key.ModuleId, out var answer))
                {
                    state.Remove(key);
                    answer(key.ContentId, action);
                }
                else
                    _modules.InvokeAction(key, action);
            }, state.BeginDrag, state.MoveDrag, state.EndDrag, state.CancelDrag,
            state.ScrollPage, state.MovePage, _modules.SubmitReply, state.SetTyping, state.OpenMenu, () => OpenSettings()) { ScrollHome = state.ScrollHome };
        // "halves": denemede ana ekranın iki yarısı iki ayrı ekran sayılır. Denemede fare yerine verilen konuma bakılır.
        (int X, int Y) testMouse = default;
        // "live": deneme adasını kullanıcı kendi faresiyle dener.
        bool realMouse = test is null || test.Contains("live");
        state.SetGameOptions(settings.Game);
        GameList.Set(settings.GamePrograms);
        var screens = _screens = new IslandScreens(state, settings.Screen, () => new IslandWindow(new IslandTheme(), input),
            test?.Contains("halves") == true ? Halves : Screens.Read, () => realMouse ? NativeMethods.CursorPosition() : testMouse,
            testing: !realMouse, watch: test is null || test.Contains("covered"));
        var (controller, window) = (screens.Main, screens.Main.Window);
        Motion.Set(settings.Motion);
        Passing.Set(settings.PassKey);
        Looks.Set(settings.Look);
        Looks.Changed += screens.Refresh;
        var gameSwitch = new GameModeSwitch(() => Dispatcher.BeginInvoke(screens.ToggleGame));
        void Play()
        {
            GameMode.Set(screens.Play.IsPlaying, screens.Play.IsBusy(state.GameOptions), screens.Play.Game?.Process ?? 0, screens.Play.Game?.Scaler ?? 0);
            bool on = screens.Play.IsOn(state.GameOptions);
            gameSwitch.Show(on);
            Quality.Limit(on ? state.GameOptions.MaxFps : 0);
        }
        screens.PlayChanged += Play;
        Play();
        GameMode.Allow(state.GameOptions.Quiet);
        state.GameOptionsChanged += () => GameMode.Allow(state.GameOptions.Quiet);
        var overlays = _overlays = new Overlays(screens, key => pluginOptions.Place(key.ModuleId, key.ContentId));
        _modules.OverlayChanged += overlays.Set;
        pluginOptions.Changed += overlays.Arrange;
        pluginOptions.PluginChanged += _modules.ChangeSettings;
        // Söz aramasını müzik modülü yapar; sıradaki şarkıyı beklemesin.
        state.LyricsChanged += () => _modules.ChangeSettings(MediaModule.ModuleId);
        Quality.Set(settings.Quality);
        Quality.Changed += screens.Refresh;
        Looks.WatchWindows(read => Dispatcher.BeginInvoke(read));
        var keyWindow = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())!;
        bool useKeys = test is null || test.Contains("hotkey");
        var keyHelper = new KeyHelper(keyWindow.Handle);
        var hotKey = new HotKey(keyWindow, 1, settings.Shortcut, useKeys, state.ToggleHidden) { Helper = keyHelper };
        var overlayKey = new HotKey(keyWindow, 2, settings.OverlayShortcut, useKeys, overlays.ToggleHidden) { AllowsSingle = true, Helper = keyHelper };
        var gameKey = new HotKey(keyWindow, 3, settings.GameShortcut, useKeys, screens.ToggleGame) { AllowsSingle = true, Helper = keyHelper };
        HotKey[] keys = [hotKey, overlayKey, gameKey];
        // Tek tuş yalnızca oyun öndeyken kısayoldur; yoksa Home yazı yazarken çalışmazdı.
        var gameFront = _gameFront = new GameFront(() => screens.Play.Game);
        gameFront.Changed += (on, elevated) =>
        {
            if (elevated && useKeys)
                keyHelper.Start();
            foreach (var key in keys)
                key.SetInGame(on, elevated);
        };
        keyHelper.Ready += () =>
        {
            foreach (var key in keys)
                key.Refresh();
        };
        foreach (var key in keys)
            key.Unreachable = () => KeyHelper.IsInstalled ? null : gameFront.Elevated;
        screens.PlayChanged += gameFront.Update;
        gameFront.Update();

        var drops = new FileDrops();
        void Attach(IslandController island) => drops.Attach(island.Window, state, ShelfContent.Page,
            (x, y, ctrl) => island.CheckKey(over: true, x, y, ctrl, held: true), () => screens.Activate(island));
        foreach (var island in screens.Islands)
            Attach(island);
        screens.Added += Attach;

        var calendar = new CalendarLink(test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "calendar.bin") : Option("calendarfile="));
        // Denemede gerçek Google hesabı kullanılmaz; "googlehost=adres" sahte bir sunucuya bağlanır, izin sayfasını tarayıcısız açar.
        string? googleHost = Option("googlehost=");
        var google = new GoogleAccount(test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "google.bin") : Option("googlefile="),
            test is null ? GoogleClient.Load() : googleHost is null ? null : new GoogleClient("deneme", "deneme"),
            page => { if (googleHost is null) OpenPage(page); else _ = new HttpClient().GetAsync(page); }, googleHost);
        var city = new WeatherCity(test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "weather.json") : Option("weatherfile="));
        var notices = new NoticeOptions(settings.Notices ?? NoticeSettings.Default);
        notices.ShowsInGames = state.GameOptions.Messages;
        state.GameOptionsChanged += () => notices.ShowsInGames = state.GameOptions.Messages;
        state.Changed += _ => notices.IslandHidden = state.Hidden.HasFlag(HideReasons.User);
        var clips = new ClipOptions(settings.Clips);
        var pins = new PinOptions(settings.Apps);
        // "noticeapp=kimlik": denemede kullanıcının gerçek bildirimleri görünmez ve silinemez.
        var choices = Modules(() => state.Lyrics.Mode != LyricsMode.Off, notices, Option("noticeapp="),
            test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "timer.json") : Option("timerfile="),
            test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "todo.bin") : Option("todofile="),
            new Microphones(test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "microphones.json") : Option("micfile=")), gameSwitch,
            () => Dispatcher.BeginInvoke(state.Close), drops,
            () => new CalendarModule(calendar, google, test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "events.bin") : Option("eventsfile="), OpenPage),
            () => new WeatherModule(city, () => Dispatcher.BeginInvoke(() =>
            {
                state.Close();
                OpenSettings();
                _settingsWindow?.ShowLinks();
            }), Option("weatherhost=")), clips, pins);

        // Denemede tarayıcı açılmaz.
        void OpenPage(Uri page)
        {
            if (test is null)
                Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose();
            else
                FileLog.Write("test", $"Would open page: {page.AbsoluteUri}");
        }
        var trust = new PluginTrust(settings.PluginHashes, settings.EnabledPlugins ?? []);
        trusted = trust;
        foreach (var (id, hash) in updatedPlugins)
            trust.Approve(id, hash);
        ModuleChoice PluginChoice(PluginManifest p) => new(p.Id, p.Name, () => PluginLoader.Create(plugins.Folder, p, trust), IsPlugin: true) { Opening = () => trust.Approve(p.Id) };
        var switches = new ModuleSwitches(_modules,
            [.. choices.Where(m => test is null || m.Id == ClockModule.ModuleId || test.Contains(m.Id)),
                .. plugins.Usable.Select(PluginChoice)], settings.DisabledModules, settings.EnabledPlugins);
        addPlugin = id =>
        {
            var plugin = PluginLoader.Read(Path.Combine(plugins.Folder, id), taken);
            plugins.Set(plugin);
            if (plugin is not { Error: null, Manifest: { } manifest })
                return;
            PageList.Add(manifest);
            pluginOptions.Learn(manifest);
            switches.Add(PluginChoice(manifest));
            state.AddPages(manifest.Pages.Select(p => p.Key));
        };
        removePlugin = id =>
        {
            if (plugins.Usable.FirstOrDefault(p => p.Id == id) is { } manifest)
                Task.Run(() => PluginLoader.CleanUpAsync(plugins.Folder, manifest, trust, m => FileLog.Write("plugins", m))).Wait();
            // Önce sayfası unutulur; yoksa Menüler'de boş kutusu kalır.
            PageList.Remove(id);
            switches.Remove(id);
            trust.Forget(id);
            pluginOptions.Forget(id);
            plugins.Remove(id);
        };
        account = new StoreAccount(test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "account.bin") : Option("accountfile="),
            page => { if (test is null || storeHost is null) OpenPage(page); else _ = new HttpClient().GetAsync(page); }, test is null ? null : storeHost ?? "http://127.0.0.1:9");
        account.Returned += () =>
        {
            if (_settingsWindow is not null)
                OpenSettings();
        };
        trust.Refused += id => Dispatcher.BeginInvoke(() =>
        {
            FileLog.Write("plugins", $"{id} didn't start: its files changed since it was approved");
            // Bu arada kaldırılmış olabilir.
            if (plugins.Usable.FirstOrDefault(p => p.Id == id) is { } changed)
                state.Notify(PluginNotice.Changed(id, changed.Name));
        });
        answers[PluginNotice.ModuleId] = (id, action) => switches.Set(id, action == PluginNotice.TrustAction);
        answers[CrashNotice.ModuleId] = (_, action) =>
        {
            if (action == CrashNotice.ShowAction)
                OpenSettings(updates: true);
            else
                crash.Delete();
        };
        // "updatehost=adres" ve "updatekey=anahtar" yalnızca Debug derlemesinde geçer.
        var updater = _updater = new Updater(test is null ? Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "updates.json") : Option("updatefile="),
            settings.Updates, settings.UpdateAlerts, Option("updatehost="), Option("updatekey="))
        {
            // Raftaki dosyalar yeniden açılınca kaybolur, susturulmuş mikrofon açılabilir.
            IsQuiet = () => NativeMethods.IdleTime() > TimeSpan.FromMinutes(5) && state.Current.Sensors == SensorUse.None
                && state.Current.Mode != IslandMode.Expanded && state.Current.Contents.All(c => c.Key != ShelfContent.Page),
            Tell = (version, news) => state.Notify(UpdateNotice.Installed(version, news.Title)),
            Ask = (version, headline) =>
            {
                if (state.Hidden != HideReasons.None)
                    return false;
                state.Notify(UpdateNotice.Build(version, headline));
                return true;
            },
            Close = Quit,
        };
        updater.OfferChanged += () => state.SetUpdate(updater.Offer);
        bool wasHidden = false;
        state.Changed += _ =>
        {
            bool hidden = state.Hidden != HideReasons.None, back = wasHidden && !hidden;
            wasHidden = hidden;
            if (back)
                Dispatcher.BeginInvoke(updater.AskNow);
        };
        answers[UpdateNotice.ModuleId] = async (id, action) =>
        {
            if (action == UpdateNotice.LaterAction)
                updater.Later();
            if (action is UpdateNotice.NewsAction or UpdateNotice.OwnNewsAction)
                OpenSettings(updates: true, news: true);
            if (action != UpdateNotice.InstallAction)
                return;
            if (id != UpdateNotice.MenuId) // Menü kendi satırında gösterir.
                OpenSettings(updates: true); // İndirme ve olası sorun orada görünür.
            await updater.InstallAsync();
        };
        if (file is not null)
        {
            _save = () => file.Save(new IslandSettings(state.Order, state.LastPage, switches.Disabled, state.Layouts, state.Lyrics, notices.Settings, state.Choices, switches.EnabledPlugins) { Language = language.Selected, Motion = Motion.Mode, PassKey = Passing.Key, Look = Looks.Current, Shortcut = hotKey.Shortcut, OverlayShortcut = overlayKey.Shortcut, GameShortcut = gameKey.Shortcut, GamePrograms = GameList.Programs, Screen = screens.Choice, Clips = clips.Settings, PluginHashes = trust.Approved, Updates = updater.Mode, UpdateAlerts = updater.Alerts, SetupPending = setup.Pending, Game = state.GameOptions, Quality = Quality.Chosen, PluginOptionsOff = pluginOptions.Off, PluginOptionsOn = pluginOptions.On, PluginChoices = pluginOptions.Choices, OverlayPlaces = pluginOptions.Places, Homes = state.Homes, Apps = pins.Pins });
            pluginOptions.Changed += _save;
            notices.Changed += _save;
            language.Changed += _save;
            Motion.Changed += _save;
            Quality.Changed += _save;
            Passing.Changed += _save;
            Looks.Changed += _save;
            hotKey.Changed += _save;
            overlayKey.Changed += _save;
            gameKey.Changed += _save;
            GameList.Changed += _save;
            screens.Changed += _save;
            clips.Changed += _save;
            pins.Changed += _save;
            updater.ModeChanged += _save;
            setup.Changed += _save;
            trust.Changed += () => Dispatcher.BeginInvoke(_save);
            state.LyricsChanged += _save;
            state.GameOptionsChanged += _save;
            state.LayoutsChanged += _save;
            state.PagesChanged += _save;
            switches.Changed += _save;
            if (updatedPlugins.Count > 0)
                _save(); // Yeni özetler, eklentiler başlamadan yazılsın.
            // Sayfa ve sıra panel açıkken sık değişebilir; kapanınca bir kez yazılır.
            state.PanelChanged += open => { if (!open) _save(); };
        }
        _settings = () => new SettingsWindow(state, switches, notices, plugins, calendar, google, city, language, hotKey, gameKey, keyHelper, screens, clips, pins, updater, crash, OpenPage, setup, ReopenSettings,
            new StoreLinks(store, account, plugins, switches, pluginOptions, overlayKey, screens, state, OpenPage, language.Restart))
            { ShowActivated = test is null };
        switches.StartEnabled();
        WarmSettings();
        _ = updater.RunAsync();
        if (crash.Report is not null)
            state.Notify(CrashNotice.Build());
        if (test is null || test.Contains("flyout"))
        {
            var flyout = _flyout = new WindowsFlyout();
            // Windows'un tek penceresi hem sesi hem parlaklığı gösterir; ada ikisini de gösterebiliyorsa gizlenir.
            void Update() => flyout.Set((state.Hidden == HideReasons.None || state.Hidden == HideReasons.Fullscreen && state.GameOptions.Volume) && switches.IsOn(VolumeModule.ModuleId) && switches.IsOn(IndicatorContent.ModuleId));
            state.Changed += _ => Update();
            switches.Changed += Update;
            switches.Faulted += Update;
            Update();
        }
        var testModule = new TestModule(test ?? []);
        _modules.Start(testModule);
        if (test is not null)
        {
            window.Closed += (_, _) => Quit();
            var source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())!;
            source.AddHook(TestWheel);
            source.AddHook((nint _, int msg, nint wParam, nint lParam, ref bool _) =>
            {
                if (msg == 0x8000 + 7)
                    window.FocusReply();
                if (msg == 0x8000 + 8)
                    OpenSettings();
                if (msg == 0x8000 + 10)
                    (wParam < 2 ? controller : screens.Last).SetHovered(wParam is 1 or 3, new Point((short)lParam, (short)(lParam >> 16)));
                if (msg == 0x8000 + 15)
                    Dispatcher.BeginInvoke(() => throw new InvalidOperationException("crash test: secret text"));
                if (msg == 0x8000 + 13)
                    testMouse = ((short)lParam, (short)(lParam >> 16));
                if (msg == 0x8000 + 14 && screens.Available.ElementAtOrDefault((int)wParam) is { } blocked)
                {
                    // 1 tam ekran video, 2 tam ekran oyun, 3 pencerede oyun, 4 büyütülen oyun.
                    screens.SetApp(blocked.Id, lParam == 0 ? null : lParam == 1 ? new ScreenApp()
                        : new ScreenApp(1, "Deneme oyunu", lParam != 3, lParam == 4, lParam == 3 ? blocked.Bounds with { Bottom = blocked.Bounds.Bottom - 300 } : null));
                }
                if (msg == 0x8000 + 17)
                    screens.ToggleGame();
                if (msg == 0x8000 + 12)
                    controller.CheckKey(wParam is 1 or 2, (short)lParam, (short)(lParam >> 16), wParam == 2, wParam == 3);
                if (msg == 0x8000 + 9)
                    _settingsWindow?.TestDrag((int)wParam, new Point((short)lParam, (short)(lParam >> 16)));
                if (msg == 0x8000 + 11)
                    FileLog.Write("test", $"Drop {wParam}: {TestDrop.Run(source.Handle, (int)wParam, (ushort)lParam | (lParam >> 16 << 32), Option("dropfiles=")?.Split('|') ?? [], test.Contains("dropctrl"))}");
                return 0;
            });
            source.AddHook((nint _, int msg, nint wParam, nint lParam, ref bool handled) => TestCommand(msg, wParam, lParam, state, switches, testModule, _modules));
            if (test.Contains("open"))
                state.TogglePinned();
            return;
        }
        _tray = new TrayIcon(state, screens, testModule, () => OpenSettings(), Quit);
        FileLog.Write("app", "Started");
    }

    /// <summary>
    /// Ayarlar penceresinin ilk açılışı, kodu ve stilleri o an yüklendiği için yavaştır. Ada açılınca
    /// boş bir anda ekranın dışında bir kez açılıp kapatılır.
    /// </summary>
    private async void WarmSettings()
    {
        await Task.Delay(TimeSpan.FromSeconds(1));
        // Beklenmez: ada hemen kapanırsa sıradaki iş iptal olur ve bu, çökme gibi görünürdü.
        _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
        {
            if (_settingsWindow is not null)
                return;
            if (_setup!.Pending)
            {
                OpenSettings();
                return;
            }
            var window = _settings!();
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = window.Top = -20000;
            window.ShowActivated = window.ShowInTaskbar = false;
            window.ContentRendered += (_, _) => window.Close();
            window.Show();
        });
    }

    private void OpenSettings(bool updates = false, bool news = false)
    {
        if (_settingsWindow is null)
        {
            long start = Stopwatch.GetTimestamp();
            _settingsWindow = _settings!();
            _settingsWindow.PlaceOn(_screens!.Active.Screen);
            bool setup = _setup!.Pending;
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                // Kurulumu kapatmak kalanını atlamaktır. Ada kapanıyorsa sonraki açılışta sürer.
                if (setup && !_quitting)
                    _setup.Finish();
            };
            _settingsWindow.ContentRendered += (_, _) =>
                FileLog.Write("settings", $"Window opened in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms");
            _settingsWindow.Show();
        }
        if (updates)
            _settingsWindow.ShowUpdates(news);
        if (_settingsWindow.WindowState == WindowState.Minimized)
            _settingsWindow.WindowState = WindowState.Normal;
        if (_settingsWindow.ShowActivated)
            _settingsWindow.Activate();
        // Ada odak almadığı için Windows bu isteği geri çevirebilir, pencere başkalarının arkasında kalır.
        // Bir an "her zaman üstte" olmak onu odaktan bağımsız olarak en öne getirir.
        _settingsWindow.Topmost = true;
        _settingsWindow.Topmost = false;
    }

    private void ReopenSettings()
    {
        _settingsWindow?.Close();
        OpenSettings();
    }

    private void Quit()
    {
        _quitting = true;
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _quitting = true;
        base.OnSessionEnding(e);
    }

    private static IReadOnlyList<ScreenInfo> Halves()
    {
        var whole = Screens.Read().First(s => s.IsPrimary);
        var (left, top, right, bottom) = whole.Bounds;
        int middle = (left + right) / 2;
        return [whole with { Id = "left", Number = 1, Bounds = new(left, top, middle, bottom), Work = null }, whole with { Id = "right", Number = 2, IsPrimary = false, Bounds = new(middle, top, right, bottom), Work = null }];
    }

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
        FileLog.Write("test", $"Wheel {wParam}: {target.GetType().Name}");
        handled = true;
        return 0;
    }

    /// <summary>WM_APP + 1: sayfayı taşı (wParam adım), + 2: modülü aç/kapat (wParam sıra), + 3: paneli aç/kapat, + 4: bildirim, + 5: satırın üstünde dur (wParam sıra), + 6: ses göstergesi (wParam yüzde), + 7: yanıt kutusuna tıkla, + 8: ayarları aç, + 9: ayarlarda kutu sürükle (wParam 0 bas, 1 taşı, 2 bırak; lParam: kutuların içindeki konum), + 10: fare adaya geldi veya ayrıldı (wParam 1/0, son ekrandaki ada için 3/2; lParam: pencere içi konum), + 11: "dropfiles=a|b" dosyaları (wParam 0 üstüne gel, 1 bırak, 2 vazgeç; lParam: ekran konumu), + 12: fare ekranda bu noktada (wParam 0 adada değil, 1 adada, 2 adada ve Ctrl basılı, 3 adada değil ve fare düğmesi basılı), + 13: farenin ekrandaki yeri (lParam),
    /// + 14: ekranda (wParam: sırası) program açıldı veya kapandı (lParam: 0 yok, 1 tam ekran video, 2 tam ekran oyun, 3 pencerede oyun, 4 büyütülen oyun), + 15: çök, + 16: büyük menü (wParam: sayfanın sırası), + 17: oyun modunu aç veya kapat.</summary>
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
            case 16 when state.Current.Menu?.Pages is { Count: > 0 } pages && wParam >= 0:
                state.OpenMenu(pages[(int)wParam % pages.Count].Key);
                break;
            case 16:
                state.OpenMenu();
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

    private const string RestartArgument = "--restart";
    /// <summary>Kaldırma programı verir.</summary>
    private const string ResetArgument = "--reset-windows";

    /// <summary>Yenisi, bu kopya kapanıp ayarları yazana kadar bekler.</summary>
    private void Restart(string[] args)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, RestartArgs(args)) { UseShellExecute = false })?.Dispose();
            Quit();
        }
        catch (Win32Exception e)
        {
            FileLog.Write("app", "Couldn't restart", e);
        }
    }

    private static string[] RestartArgs(string[] args) =>
        [.. args.TakeWhile(a => a != RestartArgument), RestartArgument, Environment.ProcessId.ToString(CultureInfo.InvariantCulture)];

    private static void WaitForPrevious(string[] args)
    {
        if (args is not [.., RestartArgument, var id] || !int.TryParse(id, CultureInfo.InvariantCulture, out int previous))
            return;
        try
        {
            using var process = Process.GetProcessById(previous);
            process.WaitForExit(TimeSpan.FromSeconds(10));
        }
        catch (ArgumentException)
        {
            // Çoktan kapanmış.
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _save?.Invoke();
        _tray?.Dispose();
        _overlays?.Close();
        _screens?.Close();
        _flyout?.Dispose();
        _gameFront?.Dispose();
        // Modüller havuzda kapanır; arayüz thread'ini beklemedikleri için burada beklemek güvenli.
        _modules?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        _guard?.Dispose();
        _quitSignal?.Dispose();
        base.OnExit(e);
        _updater?.Finish();
        GC.KeepAlive(_singleInstance);
    }
}
