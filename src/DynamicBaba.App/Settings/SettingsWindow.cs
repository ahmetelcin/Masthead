using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.App.Logging;
using DynamicBaba.App.Modules;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.Notifications;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Settings;

/// <summary>Ayarlar penceresi. Her değişiklik hemen uygulanır; kaydetmeyi değişen parça kendisi bildirir.</summary>
public sealed class SettingsWindow : Window
{
    private static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly IslandStateMachine _state;
    private readonly ModuleSwitches _switches;
    private readonly NoticeOptions _notices;
    private readonly ListBox _nav = new() { BorderThickness = default, Background = Brushes.Transparent, Margin = new Thickness(10, 12, 0, 12) };
    private readonly ScrollViewer _page = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(26, 18, 26, 22) };
    private readonly (string Name, string Glyph, Func<UIElement> Build)[] _sections;

    public SettingsWindow(IslandStateMachine state, ModuleSwitches switches, NoticeOptions notices)
    {
        (_state, _switches, _notices) = (state, switches, notices);
        Title = "DynamicBaba ayarları";
        (Width, Height, MinWidth, MinHeight) = (760, 600, 640, 420);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
#pragma warning disable WPF0001 // Windows 11 görünümü; değişirse yalnızca bu pencerenin görünüşü etkilenir.
        ThemeMode = ThemeMode.Dark;
#pragma warning restore WPF0001
        _sections =
        [
            ("Menüler", "\uE700", Menus), ("Kapalı ada", "\uE7C4", ClosedIsland), ("Müzik", "\uE8D6", Music),
            ("Bildirimler", "\uEA8F", Notices), ("Programlar", "\uE71D", Programs), ("Genel", "\uE713", General),
        ];
        foreach (var (name, glyph, _) in _sections)
        {
            var item = new ListBoxItem { Content = IconLine(glyph, name), Style = (Style)Application.Current.FindResource("SettingsNavItem") };
            AutomationProperties.SetName(item, name);
            _nav.Items.Add(item);
        }
        _nav.SelectionChanged += (_, _) => Rebuild(toTop: true);
        var grid = new Grid { ColumnDefinitions = { new() { Width = new GridLength(180) }, new() }, Children = { _nav, _page } };
        Grid.SetColumn(_page, 1);
        Content = grid;
        _nav.SelectedIndex = 0;
        // Açıkken başka yerden değişmiş olabilir: ör. sayfa adada sürüklendi, yeni uygulama bildirim gönderdi.
        Activated += (_, _) => Rebuild(toTop: false);
    }

    private void Rebuild(bool toTop)
    {
        _page.Content = _sections[Math.Max(0, _nav.SelectedIndex)].Build();
        if (toTop)
            _page.ScrollToTop();
    }

    private UIElement Menus()
    {
        var known = PageList.Known.ToDictionary(p => p.Key);
        ContentKey[] keys = [.. _state.Order.Where(known.ContainsKey)];
        var grid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        foreach (double width in (double[])[double.NaN, 100, 100, 92])
            grid.ColumnDefinitions.Add(new() { Width = double.IsNaN(width) ? new(1, GridUnitType.Star) : new(width) });
        void Put(UIElement element, int row, int column)
        {
            while (grid.RowDefinitions.Count <= row)
                grid.RowDefinitions.Add(new() { Height = GridLength.Auto, MinHeight = row == 0 ? 0 : 42 });
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }
        foreach (var (text, i) in new[] { "Küçük ada", "Büyük menü", "Sıra" }.Select((t, i) => (t, i)))
            Put(new TextBlock { Text = text, FontSize = 12, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) }, 0, i + 1);
        for (int i = 0; i < keys.Length; i++)
        {
            int index = i;
            var page = known[keys[i]];
            bool on = _switches.IsOn(page.Key.ModuleId);
            Put(IconLine(page.Glyph, page.Name, on ? page.Note : "Programlar bölümünde kapalı"), i + 1, 0);
            foreach (var menu in Enum.GetValues<PageMenu>())
            {
                var tick = Tick($"{page.Name}: {(menu == PageMenu.Small ? "küçük ada" : "büyük menü")}", "", _state.Choices.Shows(menu, page.Key),
                    shown => _state.SetChoices(_state.Choices.Set(menu, page.Key, shown)));
                tick.HorizontalAlignment = HorizontalAlignment.Center;
                tick.MinWidth = 0;
                Put(tick, i + 1, (int)menu + 1);
            }
            Button Arrow(string glyph, int to) => new()
            {
                Content = new TextBlock { Text = glyph, FontFamily = Icons, FontSize = 11 },
                Width = 34,
                Height = 28,
                Padding = default,
                Margin = new Thickness(3, 0, 3, 0),
                IsEnabled = to >= 0 && to < keys.Length,
            };
            var arrows = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            foreach (var (button, to) in new[] { (Arrow("\uE70E", i - 1), i - 1), (Arrow("\uE70D", i + 1), i + 1) })
            {
                AutomationProperties.SetName(button, $"{page.Name}: {(to < index ? "yukarı" : "aşağı")}");
                button.Click += (_, _) =>
                {
                    _state.Move(keys, page.Key, to);
                    Rebuild(toTop: false);
                };
                arrows.Children.Add(button);
            }
            Put(arrows, i + 1, 3);
        }
        return Section("Menüler", "Küçük ada fareyi getirince, büyük menü ev simgesine basınca açılır. Büyük menüde tiki kaldırılanlar ok tuşunun arkasında durur. Sıra iki menüde de geçerlidir.", grid);
    }

    private UIElement ClosedIsland()
    {
        StackPanel Group(string name, bool music, Func<ClosedLayouts, ClosedLayout> get, Func<ClosedLayouts, ClosedLayout, ClosedLayouts> set)
        {
            var slots = Enum.GetValues<ClosedSlot>().Where(s => music || !ClosedSlots.NeedsMusic(s)).Select(s => (s, ClosedSlots.Name(s))).ToArray();
            FrameworkElement Position(string title, Func<ClosedLayout, ClosedSlot> read, Func<ClosedLayout, ClosedSlot, ClosedLayout> write) =>
                Choice(title, $"{name}: {title}", slots, read(get(_state.Layouts)), slot => _state.SetLayouts(set(_state.Layouts, write(get(_state.Layouts), slot))));
            return Stack(Heading(name),
                Position("Sol", l => l.Left, (l, s) => l with { Left = s }),
                Position("Orta", l => l.Center, (l, s) => l with { Center = s }),
                Position("Sağ", l => l.Right, (l, s) => l with { Right = s }));
        }
        var reset = new Button { Content = "Varsayılana dön", Margin = new Thickness(0, 18, 0, 0) };
        reset.Click += (_, _) =>
        {
            _state.SetLayouts(ClosedLayouts.Default);
            Rebuild(toTop: false);
        };
        return Section("Kapalı ada", "Ada kapalıyken solda, ortada ve sağda ne duracağı.",
            Group("Boşta", false, l => l.Idle, (l, v) => l with { Idle = v }),
            Group("Müzik çalarken", true, l => l.Music, (l, v) => l with { Music = v }), reset);
    }

    private UIElement Music() => Section("Müzik", null,
        Choice("Şarkı sözü", "Şarkı sözü", [(LyricsMode.Off, "Kapalı"), (LyricsMode.PanelOnly, "Yalnızca ada açıkken"), (LyricsMode.WhenClear, "Orada pencere yokken"), (LyricsMode.Always, "Her zaman")],
            _state.Lyrics.Mode, v => _state.SetLyrics(_state.Lyrics with { Mode = v })),
        Choice("Sözün yeri", "Sözün yeri", [(LyricsPlace.Below, "Altta"), (LyricsPlace.Left, "Solda"), (LyricsPlace.Right, "Sağda")],
            _state.Lyrics.Place, v => _state.SetLyrics(_state.Lyrics with { Place = v })));

    private UIElement Notices()
    {
        var apps = _notices.Apps;
        return Section("Bildirimler", null,
            [Tick("Metni gizle", "Metni gizle", _notices.Settings.HideText, on => _notices.Set(_notices.Settings with { HideText = on })),
            Note("Gönderen ve mesaj yerine yalnızca uygulamanın adı görünür."),
            Heading("Bildirimi görünecek uygulamalar"),
            .. apps.Select(app => Tick(app.Name, app.Name, _notices.Settings.Shows(app.Id), on =>
            {
                if (on != _notices.Settings.Shows(app.Id))
                    _notices.Set(_notices.Settings.Toggle(app));
            })),
            .. apps.Count == 0 ? new UIElement[] { Note("Henüz bildirim gönderen uygulama yok; gönderdikçe burada listelenir.") } : []]);
    }

    private UIElement Programs() => Section("Programlar", "Kapatılan program hiç çalışmaz: ne sayfası görünür ne de uyarısı gelir.",
        [.. _switches.Choices.Select(c => Tick(c.Name, c.Name, _switches.IsOn(c.Id), on => _switches.Set(c.Id, on)))]);

    private UIElement General() => Section("Genel", null,
        Tick("Adayı göster", "Adayı göster", !_state.Hidden.HasFlag(HideReasons.User), on => _state.SetHidden(HideReasons.User, !on)),
        Tick("Windows ile başlat", "Windows ile başlat", AutoStart.IsEnabled, SetAutoStart));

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

    private static StackPanel Section(string title, string? note, params ReadOnlySpan<UIElement> children)
    {
        var stack = Stack(new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        if (note is not null)
            stack.Children.Add(Note(note));
        foreach (var child in children)
            stack.Children.Add(child);
        return stack;
    }

    private static StackPanel Stack(params ReadOnlySpan<UIElement> children)
    {
        var stack = new StackPanel();
        foreach (var child in children)
            stack.Children.Add(child);
        return stack;
    }

    private static TextBlock Heading(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 20, 0, 6) };

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 12.5, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };

    private static StackPanel IconLine(string glyph, string text, string? note = null)
    {
        var names = Stack(new TextBlock { Text = text });
        if (note is not null)
            names.Children.Add(new TextBlock { Text = note, FontSize = 11.5, Opacity = 0.65 });
        names.VerticalAlignment = VerticalAlignment.Center;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { new TextBlock { Text = glyph, FontFamily = Icons, FontSize = 15, Width = 28, VerticalAlignment = VerticalAlignment.Center }, names },
        };
    }

    /// <param name="name">Ekran okuyucunun söylediği ad.</param>
    private static CheckBox Tick(string name, string label, bool on, Action<bool> set)
    {
        var box = new CheckBox { Content = label.Length > 0 ? new TextBlock { Text = label } : null, IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, name);
        // Click değil: ekran okuyucu tiki tıklamadan değiştirir.
        box.Checked += (_, _) => set(true);
        box.Unchecked += (_, _) => set(false);
        return box;
    }

    private static DockPanel Choice<T>(string label, string name, (T Value, string Name)[] items, T selected, Action<T> set)
    {
        var box = new ComboBox { Width = 220, ItemsSource = items.Select(i => i.Name).ToArray(), SelectedIndex = Array.FindIndex(items, i => Equals(i.Value, selected)) };
        AutomationProperties.SetName(box, name);
        box.SelectionChanged += (_, _) => set(items[box.SelectedIndex].Value);
        DockPanel.SetDock(box, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 4, 0, 4), Children = { box, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } } };
    }
}
