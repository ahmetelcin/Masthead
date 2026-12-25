using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DynamicBaba.App.Logging;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Display;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island;

/// <summary>
/// Sabit boyutlu saydam pencere. Haplar içinde hareket eder; tamamen saydam pikseller
/// tıklamayı Windows tarafından alttaki pencereye geçirilir.
/// </summary>
public sealed class IslandWindow : Window
{
    private readonly IslandTheme _theme;
    private readonly ContentView _view;
    private readonly Func<nint> _monitor;
    private readonly IslandAnimator _animator;
    private readonly PillView _main, _mini;
    private IslandSnapshot? _snapshot;
    private ContentKey[] _unfit = [];

    /// <param name="monitor">Adanın duracağı monitör.</param>
    public IslandWindow(IslandTheme theme, IslandInput input, Func<nint> monitor)
    {
        _theme = theme;
        _view = new ContentView(theme, input);
        _monitor = monitor;
        Title = "DynamicBaba";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Width = theme.WindowWidth;
        Height = theme.WindowHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _animator = new IslandAnimator(ApplyFrame, OnSettled);
        _main = new PillView(_animator, theme.WindowWidth / 2, -theme.ClosedHeight);
        _mini = new PillView(_animator, theme.WindowWidth / 2, -theme.ClosedHeight);
        // Küçük hap altta: ayrılırken ana hapın içinden çıkıyor gibi görünür.
        Content = new Grid { Children = { _mini, _main } };
    }

    public void Apply(IslandSnapshot snapshot)
    {
        bool wasDragging = _snapshot?.Drag is not null;
        _snapshot = snapshot;
        // Sürüklenen çubuk ağaçtan çıkarsa fareyi kaybeder; bitince son durum topluca çizilir.
        if (snapshot.Drag is not null)
            return;
        if (wasDragging)
            Mouse.Capture(null);

        if (snapshot.Mode == IslandMode.Hidden)
        {
            _main.Top.Target = -_main.PillHeight.Target - _theme.TopMargin;
            _mini.Top.Target = -_theme.ClosedHeight - _theme.TopMargin;
        }
        else
        {
            if (!IsVisible)
                Show();
            var size = ShowMain(snapshot);
            var mini = snapshot.Mode == IslandMode.Split ? snapshot.Mini : null;
            double miniSize = _theme.ClosedHeight, center = _theme.WindowWidth / 2;
            double mainCenter = mini is null ? center : center - (_theme.PillGap + miniSize) / 2;

            _main.Top.Target = _mini.Top.Target = _theme.TopMargin;
            _main.PillWidth.Target = size.Width;
            _main.PillHeight.Target = size.Height;
            _main.CenterX.Target = mainCenter;

            if (mini is not null)
                _mini.Show(mini.Key, _view.Mini(mini.Content, mini.ReceivedAt));
            _mini.PillWidth.Target = _mini.PillHeight.Target = mini is null ? 0 : miniSize;
            _mini.CenterX.Target = mini is null
                ? mainCenter + size.Width / 2 - miniSize / 2
                : mainCenter + size.Width / 2 + _theme.PillGap + miniSize / 2;
        }
        _animator.Start();
    }

    private Size ShowMain(IslandSnapshot snapshot) => snapshot.Mode switch
    {
        IslandMode.Expanded => _main.Show(IslandMode.Expanded, Expanded(snapshot)),
        IslandMode.Notification => _main.Show(snapshot.Notification!, _view.Notification(snapshot.Notification!)),
        _ => _main.Show(snapshot.Main?.Key ?? default, _view.Compact(snapshot.Main?.Content, snapshot.Main?.ReceivedAt ?? 0)),
    };

    private FrameworkElement Expanded(IslandSnapshot snapshot)
    {
        var view = _view.Expanded(snapshot, out var unfit);
        // Her güncellemede değil, yalnızca sığmayanlar değişince.
        if (unfit.Length > 0 && !unfit.SequenceEqual(_unfit))
            FileLog.Write("view", $"Pencereye sığmadı: {string.Join(", ", unfit.Select(k => $"{k.ModuleId}/{k.ContentId}"))}");
        _unfit = unfit;
        return view;
    }

    private void ApplyFrame()
    {
        _main.ApplyFrame();
        _mini.ApplyFrame();
    }

    private void OnSettled()
    {
        if (_snapshot?.Mode == IslandMode.Hidden)
            Hide();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var source = (HwndSource)PresentationSource.FromVisual(this);
        nint style = NativeMethods.GetWindowLongPtr(source.Handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLongPtr(source.Handle, NativeMethods.GWL_EXSTYLE,
            style | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);
        source.AddHook(WndProc);
        Place(source.Handle);
    }

    private void Place(nint hwnd)
    {
        var (bounds, scale) = NativeMethods.Describe(_monitor());
        var target = IslandPlacement.TopCenter(bounds, scale, _theme.WindowWidth, _theme.WindowHeight);
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST,
            target.Left, target.Top, target.Width, target.Height, NativeMethods.SWP_NOACTIVATE);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return NativeMethods.MA_NOACTIVATE;
        }
        // WPF kendi boyutlandırmasını bitirdikten sonra yerleştir.
        if (msg is NativeMethods.WM_DISPLAYCHANGE or NativeMethods.WM_DPICHANGED)
            Dispatcher.BeginInvoke(() => Place(hwnd));
        return 0;
    }
}
