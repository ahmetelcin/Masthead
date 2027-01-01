using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.App.Island;
using Masthead.App.Modules;
using Masthead.App.Platform;
using Masthead.Core.Apps;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using static Masthead.App.Settings.SettingsParts;

namespace Masthead.App.Settings;

/// <summary>Adadan açılacak uygulamalar: üstte seçilenler, altta eklenebilecekler.</summary>
internal sealed class PinsPage : StackPanel
{
    private const int MaxShown = 30;

    private readonly PinOptions _pins;
    private readonly ContentView _view;
    private readonly SortableTiles _chosen;
    private readonly StackPanel _found = new();
    private readonly TextBlock _note = Note("");
    private readonly ModuleSwitches _switches;
    private readonly TextBox _search;
    private IReadOnlyList<AppPin>? _start, _running;

    public PinsPage(PinOptions pins, ModuleSwitches switches, ContentView view)
    {
        (_pins, _switches, _view) = (pins, switches, view);
        _chosen = new SortableTiles(3, Move);
        var turnOn = TextButton(Texts.Get("apps.turnOn"), () => switches.Set(AppContent.ModuleId, true));
        void ShowTurnOn() => turnOn.Visibility = switches.IsOn(AppContent.ModuleId) ? Visibility.Collapsed : Visibility.Visible;
        ShowTurnOn();
        Children.Add(turnOn);
        Children.Add(Heading(Texts.Get("apps.chosen")));
        Children.Add(_chosen);
        Children.Add(_note);
        Children.Add(Heading(Texts.Get("apps.add")));
        _search = new TextBox
        {
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            Background = Brushes.Transparent,
            BorderThickness = default,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(_search, Texts.Get("apps.search"));
        var hint = new TextBlock { Text = Texts.Get("apps.search"), Opacity = 0.5, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0) };
        _search.TextChanged += (_, _) =>
        {
            hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowFound();
        };
        var pick = TextButton(Texts.Get("apps.file"), Pick);
        pick.Margin = new Thickness(8, 0, 4, 0);
        DockPanel.SetDock(pick, Dock.Right);
        Children.Add(new DockPanel
        {
            Margin = new Thickness(4, 0, 0, 6),
            Children =
            {
                pick,
                new Border
                {
                    Child = new Grid { Children = { _search, hint } }, Height = 34, CornerRadius = new CornerRadius(17), Padding = new Thickness(12, 0, 12, 0),
                    Background = new SolidColorBrush(Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF)),
                },
            },
        });
        Children.Add(_found);
        ShowChosen();
        ShowFound();
        Loaded += async (_, _) =>
        {
            switches.Changed += ShowTurnOn;
            // Liste ve simgeler diskten gelir, pencereyi bekletmez.
            (_start, _running) = await Task.Run(() => (InstalledApps.Start(), InstalledApps.Running()));
            // Okunurken başka sayfaya geçildiyse simgeler boşuna yüklenmesin.
            if (!IsLoaded)
                return;
            ShowFound();
        };
        Unloaded += (_, _) =>
        {
            switches.Changed -= ShowTurnOn;
            AppIcons.Keep(_pins.Pins.Select(p => p.Target));
        };
    }

    private void Set(IEnumerable<AppPin> pins)
    {
        int before = _pins.Pins.Count;
        _pins.Set(pins);
        // Uygulama sabitleyen, onu adada görmek istiyordur.
        if (_pins.Pins.Count > before)
            _switches.Set(AppContent.ModuleId, true);
        ShowChosen();
        ShowFound();
    }

    private void Move(SettingsTile tile, int to)
    {
        var pins = _pins.Pins.ToList();
        var pin = (AppPin)tile.Tag;
        pins.Remove(pin);
        pins.Insert(to, pin);
        Set(pins);
        _chosen.Children[to].Focus();
    }

    private void ShowChosen()
    {
        _chosen.Set(_pins.Pins.Select(p => Tile(p, on: true)));
        _note.Text = _pins.Pins.Count == 0 ? Texts.Get("apps.none") : _pins.Pins.Count >= AppContent.Max ? Texts.Get("apps.full") : Texts.Get("apps.note");
    }

    private void ShowFound()
    {
        _found.Children.Clear();
        if (_start is null || _running is null)
        {
            _found.Children.Add(Note(Texts.Get("apps.loading")));
            return;
        }
        string text = _search.Text.Trim();
        AppPin[] Match(IReadOnlyList<AppPin> apps) => [.. apps.Where(a => !_pins.Has(a.Target) && a.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))];
        void Add(string title, AppPin[] apps)
        {
            if (apps.Length == 0)
                return;
            _found.Children.Add(Heading(title));
            _found.Children.Add(Tiles(3, apps.Take(MaxShown).Select(a => Tile(a, on: false))));
            if (apps.Length > MaxShown)
                _found.Children.Add(Note(Texts.Format("apps.rest", ("count", apps.Length - MaxShown))));
        }
        Add(Texts.Get("apps.running"), Match(_running));
        Add(Texts.Get("apps.start"), Match(_start));
        if (_found.Children.Count == 0)
            _found.Children.Add(Note(Texts.Get("apps.nothing")));
    }

    private SettingsTile Tile(AppPin app, bool on)
    {
        var icon = new IconBox(_view, 22) { Margin = new Thickness(0, 0, 9, 0) };
        LoadIcon(icon, app.Target);
        return new SettingsTile(app.Name, on, now =>
        {
            if (now != on)
                Set(on ? _pins.Pins.Where(p => p != app) : _pins.Pins.Append(app));
        }, icon) { Tag = app };
    }

    private static async void LoadIcon(IconBox box, string target)
    {
        box.Set(new("\uECAA"), Brushes.White);
        if (await Task.Run(() => AppIcons.Read(target)) is { } png)
            box.Set(new(Png: png), Brushes.White);
    }

    private void Pick()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, DereferenceLinks = false, Filter = $"{Texts.Get("page.apps")}|*.exe;*.lnk;*.url;*.appref-ms" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            Set([.. _pins.Pins, .. dialog.FileNames.Select(f => new AppPin(System.IO.Path.GetFileNameWithoutExtension(f), f))]);
    }
}
