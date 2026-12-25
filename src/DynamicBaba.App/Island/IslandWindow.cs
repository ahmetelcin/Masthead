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
    private readonly IslandInput _input;
    private readonly WheelSteps _wheel = new();
    private PageView? _page;
    private ContentRow? _notification;
    private FrameworkElement? _notificationRoot;
    private ContentKey? _unfit;
    private (ContentEntry? Entry, FrameworkElement? View) _compact, _miniFace;

    /// <param name="monitor">Adanın duracağı monitör.</param>
    public IslandWindow(IslandTheme theme, IslandInput input, Func<nint> monitor)
    {
        _theme = theme;
        _input = input;
        _view = new ContentView(theme);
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
                Show(_mini, mini.Key, ref _miniFace, mini, () => _view.Mini(mini.Content, mini.ReceivedAt));
            _mini.PillWidth.Target = _mini.PillHeight.Target = mini is null ? 0 : miniSize;
            _mini.CenterX.Target = mini is null
                ? mainCenter + size.Width / 2 - miniSize / 2
                : mainCenter + size.Width / 2 + _theme.PillGap + miniSize / 2;
        }
        _animator.Start();
    }

    private Size ShowMain(IslandSnapshot snapshot) => snapshot.Mode switch
    {
        IslandMode.Expanded => ShowPage(snapshot),
        IslandMode.Notification => ShowNotification(snapshot.Notification!),
        _ => Show(_main, snapshot.Main?.Key ?? default, ref _compact, snapshot.Main,
            () => _view.Compact(snapshot.Main?.Content, snapshot.Main?.ReceivedAt ?? 0)),
    };

    /// <summary>Görünüm aynı kalacaksa eldekini kullanır; hap boşuna yeniden kurulmaz.</summary>
    private static Size Show(PillView pill, object identity, ref (ContentEntry? Entry, FrameworkElement? View) face,
        ContentEntry? entry, Func<FrameworkElement> create)
    {
        bool changed = face.View is null || !ContentView.LooksSame(face.Entry, entry);
        if (changed)
            face = (entry, create());
        return pill.Show(identity, face.View!, changed);
    }

    private Size ShowNotification(NotificationEntry entry)
    {
        var content = new ContentEntry(entry.Key, entry.Content, entry.ReceivedAt);
        if (_notification is null || !_notification.TryUpdate(content, out _))
        {
            _notification = new ContentRow(content, _view, null);
            _notificationRoot = ContentView.Root(_notification, new Thickness(18, 10, 20, 11));
        }
        return _main.Show((IslandMode.Notification, entry.Key), _notificationRoot!);
    }

    private Size ShowPage(IslandSnapshot snapshot)
    {
        bool resized = true;
        if (_page is not null && _page.Id.Equals(PageView.IdOf(snapshot)))
            resized = _page.Update(snapshot);
        else
            _page = new PageView(_view, _input, snapshot);

        // Her güncellemede değil, yalnızca sığmayan sayfa değişince.
        var unfit = _page.Fits ? null : snapshot.Page?.Key;
        if (unfit is { } key && unfit != _unfit)
            FileLog.Write("view", $"Pencereye sığmadı: {key.ModuleId}/{key.ContentId}");
        _unfit = unfit;
        return _main.Show(_page.Id, _page.Root, resized);
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        // Kaydırıcının üstündeyken de sayfa değişir; değer yalnızca sürükleyerek değişir.
        e.Handled = true;
        if (_wheel.Add(e.Delta) is not 0 and var steps)
            _input.ScrollPage(steps);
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
