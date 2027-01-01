using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Masthead.App.Island;
using Masthead.App.Logging;
using Masthead.App.Modules;
using Masthead.App.Platform;
using Masthead.Core.Apps;
using Masthead.App.Updates;
using Masthead.Core.Calendar;
using Masthead.Core.Clipboard;
using Masthead.Core.Content;
using Masthead.Core.Display;
using Masthead.Core.Updates;
using Masthead.Core.Weather;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Masthead.Core.Notifications;
using Masthead.Core.Plugins;
using Masthead.Core.Setup;
using Masthead.Core.State;
using static Masthead.App.Settings.SettingsParts;

namespace Masthead.App.Settings;

/// <summary>
/// Ada görünümünde ayarlar penceresi. Her değişiklik hemen uygulanır; kaydetmeyi değişen parça kendisi bildirir.
/// </summary>
internal sealed partial class SettingsWindow : Window
{
    private const double PageWidth = 604, SideWidth = 158;

    /// <summary>Bölüm değişince pencere büyüyüp ekrandan taşmasın diye sabittir; uzun sayfa içinde kayar.</summary>
    private const double PageHeight = 640;

    /// <param name="Parts">Birden çoksa üstte alt başlıklar görünür.</param>
    private sealed record Section(string Name, string Glyph, params (string Name, Func<UIElement> Build)[] Parts)
    {
        /// <summary>Son bakılan alt başlık.</summary>
        public int Part { get; set; }
    }

    private readonly IslandStateMachine _state;
    private readonly ModuleSwitches _switches;
    private readonly NoticeOptions _notices;
    private readonly PluginList _plugins;
    private readonly CalendarLink _calendar;
    private readonly GoogleAccount _google;
    private readonly WeatherCity _city;
    private readonly LanguageOption _language;
    private readonly HotKey _hotKey, _gameKey;
    private readonly KeyHelper _keyHelper;
    private readonly IslandScreens _screens;
    private readonly ClipOptions _clips;
    private readonly Updater _updater;
    private readonly CrashFile _crash;
    private readonly Action<Uri> _openPage;
    private readonly SetupFlow _setup;
    private readonly StoreLinks _store;
    private readonly ContentView _view = new(new IslandTheme());
    private readonly TintBrush _tint = new();
    private readonly ScrollViewer _page = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private readonly DockPanel _body = new();
    private readonly ContentControl _parts = new() { Focusable = false };
    private readonly double _width;
    private Section _section;
    private bool _choosingPrograms, _choosingGames;
    /// <summary>Pencereyi kapatıp yeniden açar.</summary>
    private readonly Action _reopen;
    private IslandTint? _color;

    public SettingsWindow(IslandStateMachine state, ModuleSwitches switches, NoticeOptions notices, PluginList plugins, CalendarLink calendar, GoogleAccount google, WeatherCity city, LanguageOption language, HotKey hotKey, HotKey gameKey, KeyHelper keyHelper, IslandScreens screens, ClipOptions clips, PinOptions pins, Updater updater, CrashFile crash, Action<Uri> openPage, SetupFlow setup, Action reopen, StoreLinks store)
    {
        (_state, _switches, _notices, _plugins, _calendar, _google, _city, _language, _hotKey, _gameKey, _keyHelper, _screens, _clips, _updater, _crash, _openPage, _setup, _reopen, _store) = (state, switches, notices, plugins, calendar, google, city, language, hotKey, gameKey, keyHelper, screens, clips, updater, crash, openPage, setup, reopen, store);
        Title = Texts.Get("settings.title");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.CanMinimize;
        SizeToContent = SizeToContent.Width;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Height = Math.Min(PageHeight, SystemParameters.WorkArea.Height - 24);
        Foreground = Brushes.White;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13.5;
        UseLayoutRounding = true;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Masthead;component/Settings/SettingsStyles.xaml", UriKind.Relative) });

        // Alt başlık bölümün adını yinelemez; iki "Menüler" yan yana durunca hangisinin ne olduğu anlaşılmıyordu.
        Section general = new(Texts.Get("settings.general"), "\uE713", (Texts.Get("general.basics"), General),
            (Texts.Get("general.updates"), Updates), (Texts.Get("feedback.title"), () => new FeedbackPage(store.Account)));
        Section features = new(Texts.Get("settings.features"), "\uE71D", (Texts.Get("programs.switches"), Programs), (Texts.Get("general.links"), Links),
            (Texts.Get("pins.title"), () => new PinsPage(pins, switches, _view)), (Texts.Get("page.clipboard"), ClipPage));
        Section[] sections =
        [
            new(Texts.Get("settings.menus"), "\uE80A", (Texts.Get("menus.pages"), () => new MenusPage(state, switches, _view, _tint.Brush)), (Texts.Get("homes.title"), () => new HomeEditor(state, switches))),
            new(Texts.Get("settings.closed"), "\uE7C4", (Texts.Get("closed.parts"), () => new ClosedPage(state, _view, _tint.Brush)), (Texts.Get("lyrics.mode"), Lyrics)),
            new(Texts.Get("settings.appearance"), "\uE790", (Texts.Get("themes.title"), Themes), (Texts.Get("general.screen"), ScreenSection), (Texts.Get("quality.title"), QualityPage)),
            new(Texts.Get("settings.notifications"), "\uEA8F", ("", NoticePage)),
            features,
            new(Texts.Get("programs.plugins"), "\uEA86", (Texts.Get("plugins.installed"), () => new StorePage(store, installed: true)), (Texts.Get("store.title"), () => new StorePage(store, installed: false))),
            new(Texts.Get("settings.game"), "\uE7FC", ("", GamePage)),
            general,
        ];
        _section = sections[0];
        var tabs = new StackPanel { Width = SideWidth, Margin = new Thickness(0, 0, 14, 0) };
        foreach (var section in sections)
        {
            var tab = new RadioButton { Content = section.Name, Tag = section.Glyph, GroupName = "sections", IsChecked = section == _section };
            tab.SetResourceReference(StyleProperty, "Tab");
            tab.Checked += (_, _) => Show(section, section.Part);
            tabs.Children.Add(tab);
        }
        void Open(Section section, Func<UIElement> part)
        {
            if (setup.Pending)
                return;
            section.Part = Array.FindIndex(section.Parts, p => p.Build == part);
            ((RadioButton)tabs.Children[Array.IndexOf(sections, section)]).IsChecked = true;
            Show(section, section.Part);
        }
        ShowUpdates = news =>
        {
            _newsOpen |= news && !setup.Pending;
            Open(general, Updates);
        };
        ShowLinks = () => Open(features, Links);
        var cross = new TextBlock { Text = "\uE8BB", FontSize = 11 };
        cross.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
        var close = new Button { Content = cross, VerticalAlignment = VerticalAlignment.Top };
        close.SetResourceReference(StyleProperty, "PlainButton");
        AutomationProperties.SetName(close, Texts.Get("settings.close"));
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        var top = new DockPanel { Children = { close, setup.Pending ? _dots : _parts }, MinHeight = 34, Margin = new Thickness(4, 0, 4, 10) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_setupBar, Dock.Bottom);
        // Bölümler solda adlarıyla durur; kurulumda yerlerinde yalnızca ilerleme noktaları vardır.
        if (!setup.Pending)
        {
            DockPanel.SetDock(tabs, Dock.Left);
            _body.Children.Add(tabs);
        }
        _body.Children.Add(top);
        _body.Children.Add(_setupBar);
        _body.Children.Add(_page);
        Content = new Border
        {
            Child = new Grid { Children = { _body } },
            Width = _width = PageWidth + 32 + (setup.Pending ? 0 : SideWidth + 14),
            Background = _tint.Brush,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(26),
            Padding = new Thickness(15, 14, 15, 14),
        };

        // Başlık çubuğu yok: boş yerinden tutulup taşınır.
        MouseLeftButtonDown += (_, e) =>
        {
            // Tuş bu arada bırakılmışsa Windows taşımayı hatayla reddeder.
            if (e.LeftButton == MouseButtonState.Pressed)
                DragMove();
        };
        // Kısayol beklerken Esc yalnızca ondan vazgeçer.
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
        // Ayarlar açıkken başka yerden değişebilenler. Sayfa burada hemen yeniden kurulmaz: pencereye dönen tıklama boşa giderdi.
        Activated += (_, _) =>
        {
            _autoStart?.IsChecked = AutoStart.IsEnabled;
            if (_choosingPrograms)
                RebuildSoon(ClipPage); // Listeye eklemek için programı şimdi açmış olabilir.
            if (_choosingGames)
                RebuildSoon(GamePage);
        };
        state.Changed += SetColor;
        state.Changed += ShowHidden;
        notices.AppFound += OnNoticeApp;
        Looks.Changed += OnLook;
        switches.Faulted += OnFaulted;
        calendar.StatusChanged += OnCalendar;
        google.StatusChanged += OnGeneral;
        google.Changed += OnGeneral;
        city.StatusChanged += OnCity;
        screens.AvailableChanged += OnGeneral;
        updater.Changed += OnUpdates;
        crash.Changed += OnUpdates;
        store.Account.Changed += OnAccount;
        Closed += (_, _) =>
        {
            state.Changed -= SetColor;
            state.Changed -= ShowHidden;
            notices.AppFound -= OnNoticeApp;
            Looks.Changed -= OnLook;
            switches.Faulted -= OnFaulted;
            calendar.StatusChanged -= OnCalendar;
            google.StatusChanged -= OnGeneral;
            google.Changed -= OnGeneral;
            city.StatusChanged -= OnCity;
            screens.AvailableChanged -= OnGeneral;
            updater.Changed -= OnUpdates;
            crash.Changed -= OnUpdates;
            store.Account.Changed -= OnAccount;
        };
        SetColor(state.Current);
        if (setup.Pending)
            StartSetup();
        else
            Show(_section, 0);
    }

    private void SetColor(IslandSnapshot snapshot)
    {
        var color = _view.ColorOf(snapshot.Song?.Content.Icon);
        var tint = Looks.Current.Tint(color);
        if (tint == _color)
            return;
        _color = tint;
        // Stillerin kullandığı fırçayı WPF dondurur; rengi değişemez, yenisi konur.
        Resources["Accent"] = new SolidColorBrush(tint.Accent.ToColor());
        _view.SetTheme(color);
        _tint.Set(color);
    }

    private void OnLook() => SetColor(_state.Current);

    /// <summary>Güncellemeleri gösterir; <c>true</c> ise yenilikleri açık olarak.</summary>
    public Action<bool> ShowUpdates { get; }

    /// <summary>Takvimin ve şehrin yazıldığı yeri gösterir.</summary>
    public Action ShowLinks { get; }

    private bool _newsOpen;

    private void Show(Section section, int part)
    {
        _section = section;
        section.Part = part;
        _parts.Content = section.Parts.Length < 2 ? null
            : Segments(section.Name, section.Parts.Select((p, i) => (i, p.Name)), part, i => Show(section, i));
        Rebuild();
        _page.ScrollToTop();
        if (!Motion.Reduced)
            _page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)).Paced());
    }

    private bool IsShown(Func<UIElement> build) => _section.Parts[_section.Part].Build == build;

    /// <summary>Gösterilmeden önce çağrılır: pencere, ayarların açıldığı adanın ekranında ortalanır.</summary>
    internal void PlaceOn(ScreenInfo screen)
    {
        var area = screen.Work ?? screen.Bounds;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Height = Math.Min(PageHeight, area.Height / screen.Scale - 24);
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        // Ölçeği farklı ekrana geçerken Windows pencereyi yeniden boyutlar ve kaydırır; ikinci sefer yerine oturtur.
        for (int i = 0; i < 2; i++)
        {
            NativeMethods.SetWindowPos(handle, 0, area.Left + (area.Width - (int)(_width * screen.Scale)) / 2, area.Top + (area.Height - (int)(Height * screen.Scale)) / 2,
                0, 0, NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOZORDER);
        }
    }

    internal void TestDrag(int step, Point at)
    {
        (_page.Content as MenusPage)?.TestDrag(step, at);
        (_page.Content as HomeEditor)?.TestDrag(step, at);
    }

    /// <summary>Kendiliğinden kapanan programın kutusu açık görünmesin.</summary>
    private void OnFaulted() => RebuildSoon(Programs, SetupPrograms, SetupAlerts);

    private void OnCalendar() => Dispatcher.BeginInvoke(() =>
    {
        if (_calendar.Address is not null)
            RebuildSoon(Links, SetupLinks);
    });

    private void OnGeneral() => Dispatcher.BeginInvoke(() => RebuildSoon(ScreenSection, Links, SetupLook, SetupLinks));

    private void OnUpdates() => Dispatcher.BeginInvoke(() => RebuildSoon(Updates));

    private void OnAccount() => RebuildSoon(SetupAccount);

    private void OnNoticeApp() => Dispatcher.BeginInvoke(() => RebuildSoon(NoticePage));

    private void OnCity() => Dispatcher.BeginInvoke(() =>
    {
        if (_city.Query is not null)
            RebuildSoon(Links, SetupLinks);
    });

    /// <summary>Ada kısayolla veya simgesinden gizlenip gösterilince kutusu da değişsin.</summary>
    private void ShowHidden(IslandSnapshot snapshot) => _visible?.IsChecked = !_state.Hidden.HasFlag(HideReasons.User);

    private int _rebuilds;

    /// <summary>
    /// Kullanıcının kendisinin yapmadığı bir değişiklikten sonra, bu sayfalardan biri açıksa yeniler. Basılı farenin
    /// bırakılması beklenir: basış ile bırakış arasında yeniden kurulan düğme tıklamayı kaybeder.
    /// </summary>
    private async void RebuildSoon(params Func<UIElement>[] pages)
    {
        if (!Array.Exists(pages, IsShown))
            return;
        int turn = ++_rebuilds;
        // Bekleyen tıklamalar bu öncelikten önce işlenir.
        await Dispatcher.Yield(DispatcherPriority.Background);
        while (NativeMethods.IsMouseDown())
        {
            await Task.Delay(30);
            await Dispatcher.Yield(DispatcherPriority.Background);
        }
        if (turn == _rebuilds && IsLoaded && Array.Exists(pages, IsShown))
            Rebuild();
    }

    private void Rebuild()
    {
        long start = Stopwatch.GetTimestamp();
        _page.Content = _section.Parts[_section.Part].Build();
        if (IslandAnimator.Trace)
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Logging.FileLog.Write("settings",
                $"{_section.Name} {_section.Part} shown in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms"));
    }

    private StackPanel Lyrics()
    {
        var section = Stack(Heading(Texts.Get("lyrics.when")),
            Chips(Texts.Get("lyrics.mode"), [(LyricsMode.Off, Texts.Get("lyrics.off")), (LyricsMode.PanelOnly, Texts.Get("lyrics.panelOnly")), (LyricsMode.WhenClear, Texts.Get("lyrics.whenClear")), (LyricsMode.Always, Texts.Get("lyrics.always"))],
                _state.Lyrics.Mode, v =>
                {
                    _state.SetLyrics(_state.Lyrics with { Mode = v });
                    Rebuild();
                }));
        // Yer, yalnızca söz kapalı adanın yanında dururken seçilir; açık adada hep alttadır.
        if (_state.Lyrics.Mode is LyricsMode.Off or LyricsMode.PanelOnly)
            return section;
        section.Children.Add(Heading(Texts.Get("lyrics.place")));
        section.Children.Add(Chips(Texts.Get("lyrics.place"), [(LyricsPlace.Left, Texts.Get("lyrics.left")), (LyricsPlace.Below, Texts.Get("lyrics.below")), (LyricsPlace.Right, Texts.Get("lyrics.right"))],
            _state.Lyrics.Place, v => _state.SetLyrics(_state.Lyrics with { Place = v })));
        return section;
    }

    /// <summary>Kapalı bildirimin ayarları bir işe yaramaz; yalnızca açma kutusu durur.</summary>
    private StackPanel NoticePage()
    {
        bool on = _switches.IsOn(NotificationModule.ModuleId);
        var page = Stack(Tiles(1, [new SettingsTile(Texts.Get("setup.notices"), "\uEA8F", on, value =>
        {
            _switches.Set(NotificationModule.ModuleId, value);
            Rebuild();
        })]));
        if (on)
        {
            page.Children.Add(Notices());
            page.Children.Add(Tones());
            page.Children.Add(NoticeApps());
        }
        return page;
    }

    private StackPanel Notices() => Stack(
        Tiles(1, [new SettingsTile(Texts.Get("notices.hideBanners"), "\uE7ED", _notices.Settings.HideBanners, on => _notices.Set(_notices.Settings with { HideBanners = on }))
            { Note = Texts.Get("notices.hideBannersNote") }]),
        Tiles(1, [new SettingsTile(Texts.Get("notices.hideText"), "\uED1A", _notices.Settings.HideText, on => _notices.Set(_notices.Settings with { HideText = on }))
            { Note = Texts.Get("notices.hideTextNote") }]),
        Note(Texts.Get("notices.quietNote")));

    private StackPanel Tones()
    {
        var section = Stack(Heading(Texts.Get("notices.tone")), Chips(Texts.Get("notices.tone"), [(null, Texts.Get("notices.toneWindows")), .. NoticeTone.All.Select(t => ((string?)t.Id, t.Name))], _notices.Settings.Tone, v =>
        {
            bool same = v is null == _notices.Settings.Tone is null;
            SetTone(_notices.Settings with { Tone = v });
            if (!same)
                Rebuild();
        }));
        // Windows'un sesinin düzeyini ada değiştiremez.
        if (_notices.Settings.Tone is null)
            return section;
        section.Children.Add(Heading(Texts.Get("notices.volume")));
        section.Children.Add(Chips(Texts.Get("notices.volume"), [(NoticeVolume.Low, Texts.Get("notices.low")), (NoticeVolume.Medium, Texts.Get("notices.medium")), (NoticeVolume.High, Texts.Get("notices.high"))], _notices.Settings.Volume, v => SetTone(_notices.Settings with { Volume = v })));
        section.Children.Add(Note(Texts.Get("notices.toneNote")));
        return section;
    }

    private StackPanel NoticeApps()
    {
        var apps = _notices.Apps;
        return Stack(Heading(Texts.Get("notices.apps")), apps.Count == 0 ? Note(Texts.Get("notices.noApps"))
            : Tiles(3, apps.Select(app => new SettingsTile(app.Name, null, _notices.Settings.Shows(app.Id), on =>
            {
                if (on != _notices.Settings.Shows(app.Id))
                    _notices.Set(_notices.Settings.Toggle(app));
            }))));
    }

    private void SetTone(NoticeSettings settings)
    {
        _notices.Set(settings);
        if (settings.Tone is { } tone)
            TonePlayer.Play(tone, settings.Volume);
    }

    private StackPanel Programs() => Stack(
        Tiles(3, _switches.Choices.Where(c => !c.IsPlugin).Select(ProgramTile)),
        Note(Texts.Get("programs.note")));

    private SettingsTile ProgramTile(ModuleChoice choice) =>
        new(choice.Name, PageList.Known.FirstOrDefault(p => p.Key.ModuleId == choice.Id)?.Glyph ?? "\uE71D", _switches.IsOn(choice.Id), on =>
        {
            _switches.Set(choice.Id, on);
            // Eklentinin eski hatası silinir, kurulumda pano kendi seçeneklerini açar.
            if (choice.IsPlugin || choice.Id == ClipContent.ModuleId)
                Rebuild();
        })
        {
            Note = _switches.FaultOf(choice.Id) ?? (_plugins.Usable.FirstOrDefault(p => p.Id == choice.Id) is { } plugin ? Texts.Format("programs.version", ("version", plugin.Version)) : null),
        };

    private StackPanel ClipPage()
    {
        var page = Stack(Tiles(1, [new SettingsTile(Texts.Get("page.clipboard"), "\uE77F", _switches.IsOn(ClipContent.ModuleId), on =>
        {
            _switches.Set(ClipContent.ModuleId, on);
            Rebuild();
        })]));
        if (_switches.IsOn(ClipContent.ModuleId))
            page.Children.Add(ClipSection());
        return page;
    }

    private StackPanel ClipSection() => Stack(ClipRules(), ClipPrograms());

    private StackPanel ClipRules() => Stack(
        Tiles(1, [new SettingsTile(Texts.Get("clip.skipSecrets"), "\uE72E", _clips.Settings.SkipSecrets, on => _clips.Set(_clips.Settings with { SkipSecrets = on }))
            { Note = Texts.Get("clip.skipSecretsNote") }]),
        Tiles(1, [new SettingsTile(Texts.Get("clip.maskSuspects"), "\uED1A", _clips.Settings.MaskSuspects, on => _clips.Set(_clips.Settings with { MaskSuspects = on }))
            { Note = Texts.Get("clip.maskSuspectsNote") }]),
        Tiles(1, [new SettingsTile(Texts.Get("clip.clearOnLock"), "\uE7E8", _clips.Settings.ClearOnLock, on => _clips.Set(_clips.Settings with { ClearOnLock = on }))
            { Note = Texts.Get("clip.clearOnLockNote") }]),
        Heading(Texts.Get("clip.keep")),
        Chips(Texts.Get("clip.keep"), [(ClipKeep.TenMinutes, Texts.Get("clip.keepMinutes")), (ClipKeep.Hour, Texts.Get("clip.keepHour")), (ClipKeep.Day, Texts.Get("clip.keepDay")), (ClipKeep.UntilClosed, Texts.Get("clip.keepAll"))],
            _clips.Settings.Keep, v => _clips.Set(_clips.Settings with { Keep = v })),
        Note(Texts.Get("clip.keepNote")));

    /// <summary>Listedekiler ve kapatılan hazır olanlar; altında, eklenebilecek açık programlar.</summary>
    private StackPanel ClipPrograms()
    {
        var listed = _clips.Settings.Programs;
        if (!_choosingPrograms)
        {
            return Stack(Heading(Texts.Get("clip.programs")), Note(listed.Count == 0 ? Texts.Get("clip.noPrograms") : string.Join(", ", listed)), TextButton(Texts.Get("clip.choose"), () =>
            {
                _choosingPrograms = true;
                Rebuild();
            }));
        }
        SettingsTile Tile(string name, bool on) => new(name, null, on, add =>
        {
            _clips.Set(_clips.Settings with { Programs = add ? [.. listed, name] : [.. listed.Where(p => !p.Equals(name, StringComparison.OrdinalIgnoreCase))] });
            Rebuild();
        });
        string[] open = [.. NativeMethods.WindowProcesses().Where(id => id != Environment.ProcessId).Select(NativeMethods.ProcessName).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).Where(p => !ClipSource.IsListed(p, listed) && !ClipSource.IsListed(p, ClipSource.DefaultPrograms) && !ClipSource.IsListed(p, ClipSource.WindowsParts)).Order(StringComparer.CurrentCultureIgnoreCase)];
        return Stack(
            Heading(Texts.Get("clip.programs")),
            Tiles(3, ClipSource.DefaultPrograms.Union(listed, StringComparer.OrdinalIgnoreCase).Select(p => Tile(p, listed.Contains(p, StringComparer.OrdinalIgnoreCase)))),
            open.Length == 0 ? new StackPanel() : Stack(Note(Texts.Get("clip.programsOpen")), Tiles(3, open.Select(p => Tile(p, false)))));
    }

    /// <summary>Genel sayfasında, başka yerden de değişebilen iki kutu.</summary>
    private SettingsTile? _visible, _autoStart;

    private StackPanel General() => Stack(
        Tiles(2,
        [
            _visible = new SettingsTile(Texts.Get("general.show"), "\uE7B3", !_state.Hidden.HasFlag(HideReasons.User), on => _state.SetHidden(HideReasons.User, !on)),
            _autoStart = new SettingsTile(Texts.Get("general.autostart"), "\uE7E8", AutoStart.IsEnabled, SetAutoStart),
        ]),
        Heading(Texts.Get("general.language")),
        LanguageSection(),
        Heading(Texts.Get("general.shortcut")),
        new ShortcutField(_hotKey, Texts.Get("general.shortcut"), Texts.Get("shortcut.note")),
        Heading(Texts.Get("general.passKey")),
        Chips(Texts.Get("general.passKey"), [(PassKey.Ctrl, "Ctrl"), (PassKey.Alt, "Alt"), (PassKey.Shift, "Shift"), (PassKey.Off, Texts.Get("general.passKeyOff"))], Passing.Key, Passing.Set),
        Note(Texts.Get("general.passKeyNote")),
        Heading(Texts.Get("setup.title")),
        TextButton(Texts.Get("setup.again"), () =>
        {
            _setup.Restart();
            _reopen();
        }));

    /// <summary>Tek tek seçimler görünüyor.</summary>
    private bool _fineQuality;

    private StackPanel QualityPage()
    {
        void Set(QualityOptions options)
        {
            Quality.Set(options);
            Rebuild(); // Hazır seçim ile tek tek seçimler birbirini izler.
        }
        var now = Quality.Chosen;
        // Hazır ayarlardan biri seçili değilse hangisinin değiştiği görünsün.
        _fineQuality |= now != QualityOptions.Performance && now != QualityOptions.Balanced && now != QualityOptions.Best;
        var page = Stack(
            Heading(Texts.Get("quality.preset")),
            Chips(Texts.Get("quality.preset"), [(QualityOptions.Performance, Texts.Get("quality.performance")), (QualityOptions.Balanced, Texts.Get("quality.balanced")), (QualityOptions.Best, Texts.Get("quality.best"))], now, Set),
            Note(Texts.Get("quality.presetNote")),
            MotionSection());
        page.Children.Add(!_fineQuality ? TextButton(Texts.Get("quality.fine"), () =>
        {
            _fineQuality = true;
            Rebuild();
        }) : Stack(
            Heading(Texts.Get("quality.fps")),
            Chips(Texts.Get("quality.fps"), QualityOptions.Rates.Select(r => (r, r == 0 ? Texts.Get("quality.fpsScreen") : r.ToString(CultureInfo.InvariantCulture))), now.Fps, v => Set(Quality.Chosen with { Fps = v })),
            Note(Texts.Get("quality.fpsNote")),
            Heading(Texts.Get("quality.effects")),
            Tiles(2,
            [
                new SettingsTile(Texts.Get("quality.blur"), "\uE727", now.Blur, on => Set(Quality.Chosen with { Blur = on })),
                new SettingsTile(Texts.Get("quality.shadow"), "\uE7C4", now.Shadow, on => Set(Quality.Chosen with { Shadow = on })),
            ])));
        return page;
    }

    private StackPanel GamePage()
    {
        var game = _state.GameOptions;
        var screens = Stack(
            Heading(Texts.Get("game.screens")),
            Tiles(1,
            [
                new SettingsTile(Texts.Get("game.onlyThere"), "\uE7F4", game.OnlyThere, on =>
                {
                    // Hiçbiri açık değilken bu seçim bir şey yapmazdı; en azından bildirimler oyunda görünsün.
                    var now = _state.GameOptions;
                    bool none = on && now is { Volume: false, Brightness: false, Messages: false };
                    _state.SetGameOptions(now with { OnlyThere = on, Messages = now.Messages || none });
                    if (none)
                        Rebuild();
                }) { Note = Texts.Get("game.onlyThereNote") },
            ]));
        // "Her zamanki gibi" seçiliyken ada zaten her şeyi gösterir; "Sade" yerinden ayrılmaz.
        var over = game.Island == GameIsland.Normal ? new StackPanel() : Stack(
            Heading(Texts.Get("game.over")),
            Tiles(3,
            [
                new SettingsTile(Texts.Get("game.volume"), "\uE767", game.Volume, on => _state.SetGameOptions(_state.GameOptions with { Volume = on })),
                new SettingsTile(Texts.Get("game.brightness"), "\uE706", game.Brightness, on => _state.SetGameOptions(_state.GameOptions with { Brightness = on })),
                new SettingsTile(Texts.Get("game.notices"), "\uEA8F", game.Messages, on => _state.SetGameOptions(_state.GameOptions with { Messages = on })),
            ]),
            Note(Texts.Get("game.note")));
        void SetIsland(GameIsland island)
        {
            _state.SetGameOptions(_state.GameOptions with { Island = island });
            Rebuild();
        }
        return Stack(
            Tiles(2,
            [
                new SettingsTile(Texts.Get("game.auto"), "\uE7FC", game.Auto, on => _state.SetGameOptions(_state.GameOptions with { Auto = on })),
                new SettingsTile(Texts.Get("game.announce"), "\uE8BD", game.Announce, on => _state.SetGameOptions(_state.GameOptions with { Announce = on })),
            ]),
            Note(Texts.Get("game.autoNote")),
            FullscreenWatcher.Exclusive is { } alone ? Note(Texts.Format("game.exclusive", ("game", alone))) : new StackPanel(),
            Games(),
            Heading(Texts.Get("game.island")),
            Chips(Texts.Get("game.island"), [(GameIsland.Hidden, Texts.Get("game.hidden")), (GameIsland.Slim, Texts.Get("game.slim")), (GameIsland.Normal, Texts.Get("game.normal"))], game.Island, SetIsland),
            Note(Texts.Get($"game.{game.Island}Note")),
            over,
            // Tek ekranda seçecek bir şey yok; ada yalnızca gizlenecekse öteki ekrana geçer.
            _screens.Available.Count > 1 && game.Island == GameIsland.Hidden ? screens : new StackPanel(),
            Heading(Texts.Get("game.quality")),
            Chips(Texts.Get("game.quality"), QualityOptions.GameRates.Select(r => (r, r == 0 ? Texts.Get("game.normal") : $"{r} FPS")), game.MaxFps, v => _state.SetGameOptions(_state.GameOptions with { MaxFps = v })),
            Note(Texts.Get("game.qualityNote")),
            Heading(Texts.Get("game.background")),
            Tiles(1,
            [
                new SettingsTile(Texts.Get("game.quiet"), "\uE708", game.Quiet, on => _state.SetGameOptions(_state.GameOptions with { Quiet = on }))
                    { Note = Texts.Get("game.quietNote") },
            ]),
            Heading(Texts.Get("game.shortcut")),
            new ShortcutField(_gameKey, Texts.Get("game.shortcut"), Texts.Get("game.shortcutNote")),
            Tiles(1, [new SettingsTile(Texts.Get("game.elevated"), "\uE7EF", KeyHelper.IsInstalled, SetElevated) { Note = Texts.Get("game.elevatedNote") }]));
        async void SetElevated(bool on)
        {
            // Vazgeçilirse kutu eski hâline döner.
            await _keyHelper.InstallAsync(on);
            // Onay beklerken başka sayfaya geçilmiş olabilir.
            RebuildSoon(GamePage);
        }
    }

    /// <summary>Açık programlardan hangileri oyun? Yanlış bilinen burada düzeltilir.</summary>
    private UIElement Games()
    {
        if (!_choosingGames)
        {
            return TextButton(Texts.Get("game.choose"), () =>
            {
                _choosingGames = true;
                Rebuild();
            });
        }
        var programs = GameList.Programs;
        var open = InstalledApps.Running();
        // Kullanıcının seçtikleri kapalıyken de listede kalır.
        var chosen = programs.Games.Concat(programs.Others).Where(p => open.All(a => !a.Target.Equals(p, StringComparison.OrdinalIgnoreCase)))
            .Select(p => new AppPin(Path.GetFileNameWithoutExtension(p), p));
        return Stack(Note(Texts.Get("game.chooseNote")), Tiles(3, open.Concat(chosen).Select(app =>
        {
            // Mağaza klasöründeki program yalnızca tam ekranda oyun sayılır; kutusu kapalı durur ki penceredeki de açılabilsin.
            bool known = GameList.IsKnown(app.Target, full: false), sure = known == GameList.IsKnown(app.Target, full: true);
            return new SettingsTile(app.Name, null, programs.Choice(app.Target) ?? known, on => GameList.Set(GameList.Programs.Set(app.Target, on, sure ? known : null)));
        })));
    }

    private static StackPanel MotionSection() => Stack(
        Heading(Texts.Get("general.motion")),
        Chips(Texts.Get("general.motion"), [(MotionMode.Windows, Texts.Get("general.motionWindows")), (MotionMode.Full, Texts.Get("general.motionFull")), (MotionMode.Reduced, Texts.Get("general.motionReduced"))],
            Motion.Mode, Motion.Set));

    /// <summary>Renk, saydamlık ve köşeler ayrı ayrı seçilir; hepsi açık adada hemen görünür.</summary>
    private StackPanel Themes() => Stack(
        Heading(Texts.Get("themes.color")),
        ThemeChips(),
        Tiles(1, [new SettingsTile(Texts.Get("themes.song"), "\uE8D6", Looks.Current.SongColor, on => Looks.Set(Looks.Current with { SongColor = on }))
            { Note = Texts.Get("themes.songNote") }]),
        Heading(Texts.Get("themes.opacity")),
        Chips(Texts.Get("themes.opacity"), [(IslandOpacity.Solid, Texts.Get("themes.solid")), (IslandOpacity.Light, Texts.Get("themes.light")), (IslandOpacity.Clear, Texts.Get("themes.clear"))],
            Looks.Current.Opacity, v => Looks.Set(Looks.Current with { Opacity = v })),
        Heading(Texts.Get("themes.corners")),
        Chips(Texts.Get("themes.corners"), [(IslandCorners.Round, Texts.Get("themes.round")), (IslandCorners.Medium, Texts.Get("themes.medium")), (IslandCorners.Sharp, Texts.Get("themes.sharp"))],
            Looks.Current.Corners, v => Looks.Set(Looks.Current with { Corners = v })),
        Note(Texts.Get("themes.note")));

    private WrapPanel ThemeChips()
    {
        var chips = Chips(Texts.Get("themes.color"), ThemeColors.All.Select(t => (t.Id, t.Name)), Looks.Current.Theme, id =>
        {
            // Windows'un menüleri buzlu camdır; tema onlara uysun diye saydamlık da açılır, sonra değiştirilebilir.
            bool glass = id == ThemeColors.WindowsId && Looks.Current.Opacity == IslandOpacity.Solid;
            Looks.Set(Looks.Current with { Theme = id, Opacity = glass ? IslandOpacity.Clear : Looks.Current.Opacity });
            if (glass)
                Rebuild();
        });
        foreach (var (chip, theme) in chips.Children.OfType<RadioButton>().Zip(ThemeColors.All))
        {
            var sample = new Border
            {
                Width = 24,
                Height = 14,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(theme.Tint.Surface.ToColor()),
                BorderBrush = new SolidColorBrush(theme.Tint.Accent.ToColor()),
                BorderThickness = new Thickness(1.5),
                Margin = new Thickness(0, 0, 8, 0),
            };
            chip.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { sample, new TextBlock { Text = theme.Name } } };
        }
        return chips;
    }

    /// <summary>Google girişi varken gizli adres kutusu istenince açılır; çoğu kişiye gerekmez.</summary>
    private bool _addressOpen;

    private StackPanel Links() => Stack(
        Heading(Texts.Get("general.google")),
        GoogleSection(),
        _calendar.Address is null && _google.Available && !_addressOpen ? TextButton(Texts.Get("general.addressOpen"), () =>
        {
            _addressOpen = true;
            Rebuild();
        }) : Heading(Texts.Get("general.address")),
        _calendar.Address is null ? _google.Available && !_addressOpen ? new StackPanel() : CalendarField() : Stack(
            Note(_switches.IsOn(CalendarContent.ModuleId) ? _calendar.Status : Texts.Get("general.calendarOff")),
            TextButton(Texts.Get("general.addressRemove"), () =>
            {
                _calendar.Remove();
                Rebuild();
            })),
        Heading(Texts.Get("general.weather")),
        _city.Query is null ? CityField() : Stack(
            Note(_switches.IsOn(WeatherContent.ModuleId) ? _city.Status : Texts.Get("general.weatherOff")),
            TextButton(Texts.Get("general.cityChange"), () =>
            {
                _city.Remove();
                Rebuild();
            })));

    private StackPanel Updates() => Stack(
        CrashSection(),
        UpdateSection());

    private WrapPanel UpdateChips() => Chips(Texts.Get("general.updates"), [(UpdateMode.Ask, Texts.Get("update.ask")), (UpdateMode.Automatic, Texts.Get("update.automatic")), (UpdateMode.Off, Texts.Get("update.off"))],
            _updater.Mode, _updater.SetMode);

    private StackPanel UpdateSection()
    {
        var section = Stack(Note(Texts.Format("general.version", ("version", _updater.Current))));
        // Yeni sürüm varken onunkiler, yoksa kullanılan sürümünkiler gösterilir.
        if (_updater.Found is null)
            AddNews(section, _updater.OwnNews, null);
        if (!_updater.IsAvailable)
        {
            section.Children.Add(Note(Texts.Get("update.unavailable")));
            return section;
        }
        section.Children.Add(UpdateChips());
        section.Children.Add(Tiles(1, [new SettingsTile(Texts.Get("update.alerts"), "\uEA8F", _updater.Alerts, _updater.SetAlerts)]));
        section.Children.Add(Note(Texts.Get("update.alertsNote")));
        section.Children.Add(Note(Texts.Get("update.note")));
        if (_updater.Status.Length > 0)
            section.Children.Add(Note(_updater.Status));
        if (_updater.Busy)
            return section;
        if (_updater.Found is { } found)
        {
            section.Children.Add(TextButton(Texts.Format("update.install", ("version", found.Version)), () => _ = _updater.InstallAsync()));
            AddNews(section, _updater.News, _updater.Notes);
        }
        else
            section.Children.Add(TextButton(Texts.Get("update.check"), () => _ = _updater.CheckNowAsync()));
        return section;
    }

    /// <param name="page">Sürümün GitHub'daki sayfası; yeniliklerini uygulamanın okuyamadığı sürümde düğme onu açar.</param>
    private void AddNews(StackPanel section, IReadOnlyList<ReleaseNews> news, Uri? page)
    {
        if (news.Count == 0)
        {
            if (page is not null)
                section.Children.Add(TextButton(Texts.Get("update.notes"), () => _openPage(page)));
            return;
        }
        var list = Stack();
        foreach (var version in news)
        {
            list.Children.Add(Heading($"{version.Version} · {version.Title}"));
            foreach (var item in version.Items)
            {
                var icon = new TextBlock { Text = item.Glyph ?? "\uE735", FontSize = 18, Width = 36, Margin = new Thickness(2, 3, 0, 0) };
                icon.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
                list.Children.Add(Box(new DockPanel { Children = { icon, Stack(
                    new TextBlock { Text = item.Title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = item.Text, FontSize = 12.5, Opacity = 0.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) }) } }));
            }
        }
        if (page is not null)
            list.Children.Add(TextButton(Texts.Get("update.page"), () => _openPage(page)));
        list.Visibility = _newsOpen ? Visibility.Visible : Visibility.Collapsed;
        section.Children.Add(TextButton(Texts.Get("update.notes"), () =>
        {
            _newsOpen = !_newsOpen;
            list.Visibility = _newsOpen ? Visibility.Visible : Visibility.Collapsed;
        }));
        section.Children.Add(list);
    }

    /// <summary>Gidecek yazının tamamı burada görünür; adresi açmak bile hiçbir şey göndermez, formu kullanıcı gönderir.</summary>
    private StackPanel CrashSection() => _crash.Report is not { } report ? new StackPanel() : Stack(
        Heading(Texts.Get("crash.heading")),
        Note(Texts.Get("crash.note")),
        new ScrollViewer
        {
            MaxHeight = 150,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock { Text = report.Title + "\n\n" + report.Text.TrimEnd(), FontFamily = new FontFamily("Consolas"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) },
        },
        TextButton(Texts.Get("crash.send"), () =>
        {
            _openPage(report.Address);
            _crash.Delete();
        }),
        TextButton(Texts.Get("crash.delete"), _crash.Delete));

    private StackPanel ScreenSection()
    {
        var choice = _screens.Choice;
        var section = Stack(Chips(Texts.Get("general.screen"),
        [
            (choice with { Mode = ScreenMode.Primary, Id = null }, Texts.Get("screen.primary")),
            (choice with { Mode = ScreenMode.Mouse, Id = null }, Texts.Get("screen.mouse")),
            (choice with { Mode = ScreenMode.All, Id = null }, Texts.Get("screen.all")),
            // Tek ekranda seçecek bir şey yok.
            .. _screens.Available.Count < 2 ? [] : _screens.Available.Select(s => (choice with { Mode = ScreenMode.Chosen, Id = s.Id },
                Texts.Format("screen.one", ("number", s.Number), ("width", s.Bounds.Width), ("height", s.Bounds.Height)))),
        ], choice, value =>
        {
            _screens.Set(value);
            Rebuild();
        }));
        if (choice.Mode == ScreenMode.Chosen && _screens.Available.All(s => s.Id != choice.Id))
            section.Children.Add(Note(Texts.Get("screen.missing")));
        else if (_screens.Available.Count < 2)
            section.Children.Add(Note(Texts.Get("screen.single")));
        // Bütün ekranlardayken geçecek öteki ekran yok.
        if (choice.Mode == ScreenMode.All)
            section.Children.Add(Note(Texts.Get("screen.allNote")));
        else
            section.Children.Add(Tiles(1,
            [
                new SettingsTile(Texts.Get("screen.fallback"), "\uE8AB", choice.Fallback, on =>
                {
                    _screens.Set(_screens.Choice with { Fallback = on });
                    Rebuild();
                }) { Note = Texts.Get("screen.fallbackNote") },
            ]));
        // Ada yalnızca bu iki durumda ekran değiştirir.
        if (choice.Mode == ScreenMode.Mouse || choice is { Fallback: true, Mode: not ScreenMode.All })
        {
            section.Children.Add(Heading(Texts.Get("screen.speed")));
            section.Children.Add(Chips(Texts.Get("screen.speed"), [(FollowSpeed.Calm, Texts.Get("screen.calm")), (FollowSpeed.Fast, Texts.Get("screen.fast")), (FollowSpeed.Instant, Texts.Get("screen.instant"))],
                choice.Speed, speed => _screens.Set(_screens.Choice with { Speed = speed })));
            section.Children.Add(Note(Texts.Get("screen.speedNote")));
        }
        return section;
    }

    private StackPanel LanguageSection()
    {
        // Diller kendi adlarıyla yazar; yanlış dilde kalan kendininkini bulabilsin.
        var section = Stack(Chips(Texts.Get("general.language"), [("", Texts.Get("general.languageWindows")), .. LanguageOption.All], _language.Selected ?? "", code =>
        {
            _language.Set(code is "" ? null : code);
            Rebuild();
        }));
        if (_language.NeedsRestart)
        {
            section.Children.Add(Note(Texts.Get("general.languageRestart")));
            section.Children.Add(TextButton(Texts.Get("general.restart"), _language.Restart));
        }
        return section;
    }

    private StackPanel GoogleSection()
    {
        var section = new StackPanel();
        if (!_google.Available)
            section.Children.Add(Note(Texts.Get("general.googleMissing")));
        else if (_google.SignedIn)
        {
            section.Children.Add(Note(_switches.IsOn(CalendarContent.ModuleId) ? _google.Status is "" ? Texts.Get("general.connected") : _google.Status : Texts.Get("general.calendarOff")));
            section.Children.Add(TextButton(Texts.Get("general.googleSignOut"), () => _ = _google.SignOutAsync()));
        }
        else
        {
            if (_google.Status is not "")
                section.Children.Add(Note(_google.Status));
            section.Children.Add(_google.SigningIn ? TextButton(Texts.Get("general.googleCancel"), _google.CancelSignIn) : TextButton(Texts.Get("general.googleSignIn"), () => _ = _google.SignInAsync()));
            section.Children.Add(Note(Texts.Get("general.googleNote")));
        }
        return section;
    }

    private StackPanel CityField() => Stack(
        Field(Texts.Get("general.cityField"), Texts.Get("general.cityAdd"), text =>
        {
            if (_city.Set(text) is { } error)
                return error;
            // Şehri yazan, havayı görmek istiyordur.
            _switches.Set(WeatherContent.ModuleId, true);
            Rebuild();
            return null;
        }),
        Note(Texts.Get("general.cityNote")));

    private StackPanel CalendarField() => Stack(
        Note(Texts.Get("general.addressUse")),
        Field(Texts.Get("general.addressField"), Texts.Get("general.addressAdd"), text =>
        {
            if (_calendar.Set(text) is { } error)
                return error;
            Rebuild();
            return null;
        }),
        Note(Texts.Get("general.addressNote")));

    private static void SetAutoStart(bool enabled)
    {
        // Kutu, kayıt başka yerden değiştiği için de değişebilir.
        if (enabled == AutoStart.IsEnabled)
            return;
        try
        {
            AutoStart.Set(enabled);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
        {
            FileLog.Write("settings", "Couldn't change the startup entry", e);
        }
    }
}
