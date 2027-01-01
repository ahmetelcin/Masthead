using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Masthead.App.Platform;
using Masthead.Core.Content;
using Masthead.Core.Display;

namespace Masthead.App.Island;

/// <summary>
/// Oyunun üstünde duran küçük tablo. Fareyi geçirir, odak almaz ve oyuna dokunmaz: yalnızca en üstte duran ayrı bir penceredir.
/// </summary>
internal sealed class OverlayWindow : Window
{
    private const double RowHeight = 21, MinTable = 130, BarWidth = 48, BarHeight = 4, GraphHeight = 30, GraphTable = 200;

    private readonly ContentView _view = new(new IslandTheme());
    private readonly Border _box = new() { CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 7, 12, 8) };
    private readonly List<(IconBox Icon, TextBlock Label, TextBlock Note, Border? Bar, TextBlock Text, GraphLine? Graph)> _rows = [];
    private readonly nint _handle;
    private TextBlock? _title;
    private string _shape = "";
    private double _width;

    public OverlayWindow()
    {
        Title = "Masthead overlay";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = Focusable = IsHitTestVisible = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Top = -20000;
        Width = Height = 1;
        Content = ContentView.Root(_box, default);
        Paint();
        _handle = new WindowInteropHelper(this).EnsureHandle();
        NativeMethods.SetWindowLongPtr(_handle, NativeMethods.GWL_EXSTYLE, NativeMethods.GetWindowLongPtr(_handle, NativeMethods.GWL_EXSTYLE)
            | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TRANSPARENT);
        HwndSource.FromHwnd(_handle)!.AddHook((nint _, int msg, nint _, nint _, ref bool _) =>
        {
            // WPF kendi boyutlandırmasını bitirdikten sonra yerine konur.
            if (msg == NativeMethods.WM_DPICHANGED)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    // Bu arada gizlenen veya kapanan yazı geri gelmesin.
                    if (IsVisible)
                        Place(_target);
                });
            }
            return 0;
        });
    }

    private PixelRect _target;
    private bool _uncaptured;

    /// <summary>Oyunu büyüten programın görüntüsüne girmez.</summary>
    public void SetUncaptured(bool on)
    {
        if (_uncaptured != on)
            NativeMethods.SetUncaptured(_handle, _uncaptured = on);
    }

    /// <summary>Temanın rengi; oyunun üstünde okunsun diye hiçbir temada tam saydam olmaz.</summary>
    public void Paint()
    {
        var brush = new SolidColorBrush(PillView.TopShade(null)) { Opacity = 0.82 };
        brush.Freeze();
        _box.Background = brush;
        _view.SetTheme(null);
    }

    public void Write(IslandOverlay overlay)
    {
        string shape = string.Join('\n', overlay.Rows.Select(r => $"{r.Id}\t{r.Value is null}\t{r.Graph is null}").Prepend($"{overlay.Title is null}"));
        if (shape != _shape)
        {
            _shape = shape;
            Build(overlay);
        }
        if (_title is not null)
            ContentView.SetText(_title, overlay.Title!);
        for (int i = 0; i < _rows.Count; i++)
        {
            var (row, (icon, label, note, bar, text, graph)) = (overlay.Rows[i], _rows[i]);
            icon.Set(row.Icon, ContentView.Secondary);
            ContentView.SetText(label, row.Label);
            ContentView.SetText(note, row.Note ?? "");
            ContentView.SetText(text, row.Text);
            if (bar is not null)
                bar.Width = BarWidth * (row.Value ?? 0);
            graph?.Set(row.Graph!);
        }
    }

    private void Build(IslandOverlay overlay)
    {
        _rows.Clear();
        _title = null;
        _width = overlay.Rows.Any(r => r.Graph is not null) ? GraphTable : MinTable;
        var stack = new StackPanel();
        if (overlay.Title is not null)
        {
            _title = _view.Text(12, Brushes.White, FontWeights.SemiBold);
            _title.Height = RowHeight - 2;
            stack.Children.Add(_title);
        }
        foreach (var row in overlay.Rows)
        {
            var line = new DockPanel { Height = RowHeight };
            var icon = new IconBox(_view, 13) { Margin = new Thickness(0, 0, 7, 0) };
            var text = _view.Text(12.5, Brushes.White, FontWeights.SemiBold);
            text.Margin = new Thickness(10, 0, 0, 0);
            text.TextAlignment = TextAlignment.Right;
            // Rakamlar aynı enlidir; değer değişince titremez.
            text.SetValue(System.Windows.Documents.Typography.NumeralAlignmentProperty, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(text, Dock.Right);
            line.Children.Add(icon);
            line.Children.Add(text);
            Border? bar = null;
            if (row.Value is not null)
            {
                bar = new Border { Height = BarHeight, CornerRadius = new CornerRadius(BarHeight / 2), Background = _view.Accent, HorizontalAlignment = HorizontalAlignment.Left };
                var track = new Border
                {
                    Child = bar, Width = BarWidth, Height = BarHeight, CornerRadius = new CornerRadius(BarHeight / 2), Background = ContentView.Track,
                    Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                };
                DockPanel.SetDock(track, Dock.Right);
                line.Children.Add(track);
            }
            var label = _view.Text(12.5, ContentView.Secondary, FontWeights.Normal);
            var note = _view.Text(11.5, ContentView.Secondary, FontWeights.Normal);
            note.Margin = new Thickness(6, 0, 0, 0);
            line.Children.Add(label);
            line.Children.Add(note);
            stack.Children.Add(line);
            GraphLine? graph = null;
            if (row.Graph is not null)
            {
                graph = new GraphLine(_view.Accent) { Height = GraphHeight, Margin = new Thickness(0, 1, 0, 4) };
                stack.Children.Add(graph);
            }
            _rows.Add((icon, label, note, bar, text, graph));
        }
        _box.Child = stack;
    }

    /// <summary>Bu ölçekte kaplayacağı yer (fiziksel piksel). Eni yalnızca büyür; değişen sayılar tabloyu oynatmaz.</summary>
    public (int Width, int Height) Measure(double scale)
    {
        var root = (FrameworkElement)Content;
        _box.MinWidth = _width;
        root.InvalidateMeasure();
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _width = Math.Ceiling(root.DesiredSize.Width);
        return ((int)Math.Ceiling(_width * scale), (int)Math.Ceiling(root.DesiredSize.Height * scale));
    }

    public void Place(PixelRect target)
    {
        bool moved = target != _target;
        _target = target;
        if (!IsVisible)
        {
            Show();
            moved = true;
        }
        if (moved)
            NativeMethods.SetWindowPos(_handle, NativeMethods.HWND_TOPMOST, target.Left, target.Top, target.Width, target.Height, NativeMethods.SWP_NOACTIVATE);
        else
            NativeMethods.KeepOnTop(_handle); // Oyun da "her zaman üstte" olabilir.
    }
}

/// <summary>Eklentilerin katmanlarını kullanıcının seçtiği yerlerde tutar.</summary>
internal sealed class Overlays
{
    private const double Margin = 14, Gap = 8;

    private readonly IslandScreens _screens;
    private readonly Func<ContentKey, OverlayPlace> _place;
    private readonly SortedDictionary<string, (ContentKey Key, IslandOverlay Overlay, OverlayWindow? Window)> _shown = new(StringComparer.Ordinal);
    private bool _hidden;

    public Overlays(IslandScreens screens, Func<ContentKey, OverlayPlace> place)
    {
        (_screens, _place) = (screens, place);
        screens.PlayChanged += Arrange;
        screens.AvailableChanged += Arrange;
        Looks.Changed += () =>
        {
            foreach (var (_, _, window) in _shown.Values)
                window?.Paint();
        };
    }

    public void Set(ContentKey key, IslandOverlay? overlay)
    {
        string id = $"{key.ModuleId}/{key.ContentId}";
        var window = _shown.GetValueOrDefault(id).Window;
        if (overlay is null)
        {
            _shown.Remove(id);
            window?.Close();
        }
        else
        {
            window?.Write(overlay);
            _shown[id] = (key, overlay, window);
        }
        Arrange();
    }

    /// <summary>Hepsini gizler, yeniden çağrılınca getirir. Görünen tablo yokken gizlemez; sonraki oyunda çıkmaması şaşırtırdı.</summary>
    public void ToggleHidden()
    {
        if (!_hidden && !_shown.Values.Any(s => s.Window is { IsVisible: true }))
            return;
        _hidden = !_hidden;
        Arrange();
    }

    /// <summary>Yeri, ekranı veya görünürlüğü değişmiş olabilenleri yerleştirir.</summary>
    public void Arrange()
    {
        var placed = new List<(OverlayWindow Window, ScreenInfo Screen, OverlayPosition Position)>();
        foreach (var (id, (key, overlay, open)) in _shown.ToArray())
        {
            var place = _place(key);
            if (_hidden || overlay.OnlyInGame && !_screens.Play.IsPlaying || place.Pick(_screens.Available, _screens.Playing, _screens.HomeId) is not { } screen)
            {
                open?.Hide();
                continue;
            }
            var window = open;
            if (window is null)
            {
                window = new OverlayWindow();
                window.Write(overlay);
                _shown[id] = (key, overlay, window);
            }
            placed.Add((window, screen, place.Position));
        }
        foreach (var group in placed.GroupBy(p => (p.Screen, p.Position)))
        {
            var (screen, position) = group.Key;
            var windows = group.Select(p => p.Window).ToArray();
            // Oyun yokken görev çubuğunun üstüne binmez; pencerede oynanan oyunda onun içinde durur.
            var app = _screens.Play.Apps.GetValueOrDefault(screen.Id);
            var area = app is { Full: true } ? screen.Bounds : app?.Window is { } window ? window : screen.Work ?? screen.Bounds;
            var targets = OverlayPlace.Stack(area, position, [.. windows.Select(w => w.Measure(screen.Scale))],
                Pixels(Margin), Pixels(Gap), Pixels(IslandTop));
            for (int i = 0; i < windows.Length; i++)
            {
                windows[i].SetUncaptured(app is { Scaled: true });
                windows[i].Place(targets[i]);
            }
            int Pixels(double size) => (int)Math.Round(size * screen.Scale);
        }
    }

    /// <summary>Üst ortadaki tablo kapalı adanın ve oyunda gösterilen bildirimin altında başlar.</summary>
    private const double IslandTop = 34;

    public void Close()
    {
        foreach (var (_, _, window) in _shown.Values)
            window?.Close();
        _shown.Clear();
    }
}
