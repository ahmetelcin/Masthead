using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Masthead.App.Island;
using Masthead.App.Logging;
using Masthead.App.Modules;
using Masthead.App.Platform;
using Masthead.Core.Calendar;
using Masthead.Core.Content;
using Masthead.Core.Weather;
using Masthead.Core.Modules;
using Masthead.Core.Notifications;
using Masthead.Core.Plugins;
using Masthead.Core.State;
using static Masthead.App.Settings.SettingsParts;

namespace Masthead.App.Settings;

/// <summary>
/// Ada görünümünde ayarlar penceresi. Her değişiklik hemen uygulanır; kaydetmeyi değişen parça kendisi bildirir.
/// </summary>
public sealed class SettingsWindow : Window
{
    private const double PageWidth = 604;

    private readonly IslandStateMachine _state;
    private readonly ModuleSwitches _switches;
    private readonly NoticeOptions _notices;
    private readonly PluginList _plugins;
    private readonly CalendarLink _calendar;
    private readonly GoogleAccount _google;
    private readonly WeatherCity _city;
    private readonly ContentView _view = new(new IslandTheme());
    private readonly TintBrush _tint = new();
    private readonly ScrollViewer _page = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private Func<UIElement> _build;
    private CoverColor? _color;

    public SettingsWindow(IslandStateMachine state, ModuleSwitches switches, NoticeOptions notices, PluginList plugins, CalendarLink calendar, GoogleAccount google, WeatherCity city)
    {
        (_state, _switches, _notices, _plugins, _calendar, _google, _city) = (state, switches, notices, plugins, calendar, google, city);
        Title = "Masthead ayarları";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.CanMinimize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        MaxHeight = SystemParameters.WorkArea.Height - 24;
        Foreground = Brushes.White;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13.5;
        UseLayoutRounding = true;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Masthead;component/Settings/SettingsStyles.xaml", UriKind.Relative) });

        (string Name, string Glyph, Func<UIElement> Build)[] sections =
        [
            ("Menüler", "\uE80A", () => new MenusPage(state, switches, _view, _tint.Brush)),
            ("Kapalı ada", "\uE7C4", () => new ClosedPage(state, _view, _tint.Brush)),
            ("Müzik", "\uE8D6", Music), ("Bildirimler", "\uEA8F", Notices), ("Programlar", "\uE71D", Programs), ("Genel", "\uE713", General),
        ];
        _build = sections[0].Build;
        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (name, glyph, build) in sections)
        {
            var tab = new RadioButton { Content = name, Tag = glyph, GroupName = "sections", IsChecked = build == _build };
            tab.SetResourceReference(StyleProperty, "Tab");
            tab.Checked += (_, _) =>
            {
                _build = build;
                Rebuild();
                _page.ScrollToTop();
            };
            tabs.Children.Add(tab);
        }
        var cross = new TextBlock { Text = "\uE8BB", FontSize = 11 };
        cross.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
        var close = new Button { Content = cross };
        close.SetResourceReference(StyleProperty, "PlainButton");
        AutomationProperties.SetName(close, "Kapat");
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        var top = new DockPanel { Children = { close, tabs }, Margin = new Thickness(4, 0, 4, 14) };
        DockPanel.SetDock(top, Dock.Top);
        Content = new Border
        {
            Child = new DockPanel { Children = { top, _page } },
            Width = PageWidth + 32,
            Background = _tint.Brush,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(26),
            Padding = new Thickness(15, 14, 15, 14),
        };

        // Başlık çubuğu yok: boş yerinden tutulup taşınır.
        MouseLeftButtonDown += (_, _) => DragMove();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
        // Açıkken başka yerden değişmiş olabilir: ör. yeni uygulama bildirim gönderdi.
        Activated += (_, _) =>
        {
            if (_page.Content is not (MenusPage or ClosedPage))
                Rebuild();
        };
        state.Changed += SetColor;
        switches.Faulted += OnFaulted;
        calendar.StatusChanged += OnCalendar;
        google.StatusChanged += OnGoogle;
        google.Changed += OnGoogle;
        city.StatusChanged += OnCity;
        Closed += (_, _) =>
        {
            state.Changed -= SetColor;
            switches.Faulted -= OnFaulted;
            calendar.StatusChanged -= OnCalendar;
            google.StatusChanged -= OnGoogle;
            google.Changed -= OnGoogle;
            city.StatusChanged -= OnCity;
        };
        SetColor(state.Current);
        Rebuild();
    }

    private void SetColor(IslandSnapshot snapshot)
    {
        var color = _view.ColorOf(snapshot.Song?.Content.Icon);
        if (color == _color && Resources.Contains("Accent"))
            return;
        _color = color;
        // Stillerin kullandığı fırçayı WPF dondurur; rengi değişemez, yenisi konur.
        Resources["Accent"] = color is { Accent: var a } ? new SolidColorBrush(Color.FromRgb(a.R, a.G, a.B)) : Brushes.White;
        _view.SetTheme(color);
        _tint.Set(color);
    }

    internal void TestDrag(int step, Point at) => (_page.Content as MenusPage)?.TestDrag(step, at);

    /// <summary>Kendiliğinden kapanan programın kutusu açık görünmesin.</summary>
    private void OnFaulted()
    {
        if (_build == Programs)
            Rebuild();
    }

    private void OnCalendar() => Dispatcher.BeginInvoke(() =>
    {
        if (_build == General && _calendar.Address is not null)
            Rebuild();
    });

    private void OnGoogle() => Dispatcher.BeginInvoke(() =>
    {
        if (_build == General)
            Rebuild();
    });

    private void OnCity() => Dispatcher.BeginInvoke(() =>
    {
        if (_build == General && _city.Query is not null)
            Rebuild();
    });

    private void Rebuild() => _page.Content = _build();

    private StackPanel Music() => Stack(
        Heading("Şarkı sözü"),
        Chips("Şarkı sözü", [(LyricsMode.Off, "Kapalı"), (LyricsMode.PanelOnly, "Yalnızca ada açıkken"), (LyricsMode.WhenClear, "Orada pencere yokken"), (LyricsMode.Always, "Her zaman")],
            _state.Lyrics.Mode, v => _state.SetLyrics(_state.Lyrics with { Mode = v })),
        Heading("Sözün yeri"),
        Chips("Sözün yeri", [(LyricsPlace.Left, "Solda"), (LyricsPlace.Below, "Altta"), (LyricsPlace.Right, "Sağda")],
            _state.Lyrics.Place, v => _state.SetLyrics(_state.Lyrics with { Place = v })));

    private StackPanel Notices()
    {
        var apps = _notices.Apps;
        return Stack(
            Tiles(1, [new SettingsTile("Windows balonlarını gizle", "\uE7ED", _notices.Settings.HideBanners, on => _notices.Set(_notices.Settings with { HideBanners = on }))
                { Note = "Bildirimi yalnızca ada gösterir; arama ve alarmlar yine çıkar" }]),
            Tiles(1, [new SettingsTile("Metni gizle", "\uED1A", _notices.Settings.HideText, on => _notices.Set(_notices.Settings with { HideText = on }))
                { Note = "Gönderen ve mesaj yerine yalnızca uygulamanın adı görünür" }]),
            Note("Windows'ta Rahatsız etmeyin açıkken ada da bildirim göstermez; gelenler Bildirimler sayfasında birikir."),
            Heading("Bildirim sesi"),
            Chips("Bildirim sesi", [(null, "Windows'un sesi"), .. NoticeTone.All.Select(t => ((string?)t.Id, t.Name))], _notices.Settings.Tone, v => SetTone(_notices.Settings with { Tone = v })),
            Heading("Ses düzeyi"),
            Chips("Ses düzeyi", [(NoticeVolume.Low, "Kısık"), (NoticeVolume.Medium, "Orta"), (NoticeVolume.High, "Yüksek")], _notices.Settings.Volume, v => SetTone(_notices.Settings with { Volume = v })),
            Note("Seçince duyarsın. Yalnızca Windows'un standart bildirim sesinin yerine geçer; kendi sesini çalan uygulamalar, aramalar ve alarmlar değişmez."),
            Heading("Bildirimi görünecek uygulamalar"),
            apps.Count == 0 ? Note("Henüz bildirim gönderen uygulama yok; gönderdikçe burada listelenir.")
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
        Note("Kapatılan program hiç çalışmaz: ne sayfası görünür ne de uyarısı gelir."),
        Heading("Eklentiler"),
        Tiles(3, _switches.Choices.Where(c => c.IsPlugin).Select(ProgramTile)),
        BrokenPlugins(),
        Note((_plugins.Found.Count == 0 ? "Henüz eklenti yok. " : "Yeni eklenti, sen açana kadar çalışmaz. ")
            + "Eklenti adanın yapabildiği her şeyi yapabilir; yalnızca güvendiğini ekle. Klasöre eklediğin, ada yeniden açılınca burada görünür."),
        TextButton("Eklenti klasörünü aç", OpenPluginFolder));

    private SettingsTile ProgramTile(ModuleChoice choice) =>
        new(choice.Name, PageList.Known.FirstOrDefault(p => p.Key.ModuleId == choice.Id)?.Glyph ?? "\uE71D", _switches.IsOn(choice.Id), on => _switches.Set(choice.Id, on))
        {
            Note = _switches.FaultOf(choice.Id) ?? (_plugins.Usable.FirstOrDefault(p => p.Id == choice.Id) is { } plugin ? $"Sürüm {plugin.Version}" : null),
        };

    private StackPanel BrokenPlugins()
    {
        var stack = new StackPanel();
        foreach (var plugin in _plugins.Found.Where(p => p.Error is not null))
            stack.Children.Add(Note($"{plugin.Manifest?.Name ?? plugin.Folder} kullanılamıyor: {plugin.Error}"));
        return stack;
    }

    private void OpenPluginFolder()
    {
        try
        {
            Directory.CreateDirectory(_plugins.Folder);
            Process.Start(new ProcessStartInfo(_plugins.Folder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            FileLog.Write("settings", "Eklenti klasörü açılamadı", e);
        }
    }

    private StackPanel General() => Stack(
        Tiles(2,
        [
            new SettingsTile("Adayı göster", "\uE7B3", !_state.Hidden.HasFlag(HideReasons.User), on => _state.SetHidden(HideReasons.User, !on)),
            new SettingsTile("Windows ile başlat", "\uE7E8", AutoStart.IsEnabled, SetAutoStart),
        ]),
        Heading("Google Takvim"),
        GoogleSection(),
        Heading("Takvim bağlantısı"),
        _calendar.Address is null ? CalendarField() : Stack(
            Note(_switches.IsOn(CalendarContent.ModuleId) ? _calendar.Status : "Takvim programı kapalı; Programlar bölümünden açabilirsin."),
            TextButton("Bağlantıyı kaldır", () =>
            {
                _calendar.Remove();
                Rebuild();
            })),
        Heading("Hava durumu"),
        _city.Query is null ? CityField() : Stack(
            Note(_switches.IsOn(WeatherContent.ModuleId) ? _city.Status : "Hava durumu programı kapalı; Programlar bölümünden açabilirsin."),
            TextButton("Şehri değiştir", () =>
            {
                _city.Remove();
                Rebuild();
            })));

    private StackPanel GoogleSection()
    {
        var section = new StackPanel();
        if (!_google.Available)
            section.Children.Add(Note("Bu derlemede Google girişi yok; aşağıdaki bağlantı yine çalışır."));
        else if (_google.SignedIn)
        {
            section.Children.Add(Note(_switches.IsOn(CalendarContent.ModuleId) ? _google.Status is "" ? "Bağlı" : _google.Status : "Takvim programı kapalı; Programlar bölümünden açabilirsin."));
            section.Children.Add(TextButton("Google'dan çıkış yap", () => _ = _google.SignOutAsync()));
        }
        else
        {
            if (_google.Status is not "")
                section.Children.Add(Note(_google.Status));
            section.Children.Add(_google.SigningIn ? TextButton("Vazgeç", _google.CancelSignIn) : TextButton("Google ile giriş yap", () => _ = _google.SignInAsync()));
            section.Children.Add(Note("Etkinliklerin adada görünür, \"Google'a ekle\" tarayıcı açmadan ana takvimine yazar. "
                + "Parolanı Google'ın kendi sayfasında yazarsın; ada yalnızca kendi eklediği etkinlikleri siler."));
        }
        return section;
    }

    private StackPanel CityField() => Stack(
        Field("Şehir", "Göster", text =>
        {
            if (_city.Set(text) is { } error)
                return error;
            // Şehri yazan, havayı görmek istiyordur.
            _switches.Set(WeatherContent.ModuleId, true);
            Rebuild();
            return null;
        }),
        Note("Şehrini yaz, ör. İzmir. Yalnızca şehir adı ve onun yaklaşık konumu Open-Meteo.com'a gider; Windows'un konum izni kullanılmaz."));

    private StackPanel CalendarField() => Stack(
        Note("Giriş yapmadan, yalnızca okumak için. Başka takvimleri göstermek için de kullanabilirsin."),
        Field("Takvimin gizli iCal adresi", "Bağla", text =>
        {
            if (_calendar.Set(text) is { } error)
                return error;
            Rebuild();
            return null;
        }),
        Note("Google Takvim'i tarayıcıda aç: Ayarlar › takvimin adı › Takvimi entegre et › \"iCal biçimindeki gizli adres\". Kopyalayıp buraya yapıştır. "
            + "Bu adresi bilen takvimini okuyabilir; ada onu şifreleyip yalnızca bu bilgisayarda saklar ve takvimini değiştiremez."));

    private static void SetAutoStart(bool enabled)
    {
        try
        {
            AutoStart.Set(enabled);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
        {
            FileLog.Write("settings", "Başlangıç kaydı değiştirilemedi", e);
        }
    }
}
