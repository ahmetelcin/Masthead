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
    private readonly PanelView _panel;
    private readonly ShadowWindow _shadow;
    private NoticeView? _notice;
    private ClosedView? _closed, _miniClosed;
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
        _main = new PillView(_animator, theme, theme.WindowWidth / 2, -theme.ClosedHeight);
        _mini = new PillView(_animator, theme, theme.WindowWidth / 2, -theme.ClosedHeight);
        _panel = new PanelView(_view, input, _animator);
        _shadow = new ShadowWindow(theme);
        // Sahibi olduğu pencerenin hep altında kalır.
        new WindowInteropHelper(this).Owner = _shadow.Handle;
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
            // Gölge de ekranın dışına çıksın.
            _main.Top.Target = -_main.PillHeight.Target - 3 * _theme.TopMargin;
            _mini.Top.Target = -_theme.ClosedHeight - 3 * _theme.TopMargin;
        }
        else
        {
            if (!IsVisible)
            {
                _shadow.Show();
                Show();
            }
            var size = ShowMain(snapshot);
            var mini = snapshot.Mode is IslandMode.Split or IslandMode.Notification ? snapshot.Mini : null;
            double miniWidth = mini is null ? 0 : ShowMini(snapshot, mini).Width, center = _theme.WindowWidth / 2;
            double mainCenter = mini is null ? center : center - (_theme.PillGap + miniWidth) / 2;

            _main.Top.Target = _mini.Top.Target = _theme.TopMargin;
            _main.PillWidth.Target = size.Width;
            _main.PillHeight.Target = size.Height;
            _main.CenterX.Target = mainCenter;
            _main.SetTint(_view.ColorOf(Tinted(snapshot)?.Icon));

            // Küçük hap, büyüğün sağ ucunun içinden çıkar ve oraya döner.
            _mini.PillWidth.Target = miniWidth;
            _mini.PillHeight.Target = mini is null ? 0 : _theme.ClosedHeight;
            _mini.CenterX.Target = mini is null
                ? mainCenter + size.Width / 2 - _theme.ClosedHeight / 2
                : mainCenter + size.Width / 2 + _theme.PillGap + miniWidth / 2;
        }
        _animator.Start();
    }

    /// <summary>Ana hapın rengini veren müzik; başka bir şey gösteriliyorsa <c>null</c>.</summary>
    private static IslandContent? Tinted(IslandSnapshot snapshot)
    {
        var shown = snapshot.Mode switch
        {
            IslandMode.Expanded => snapshot.Page?.Content,
            IslandMode.Notification => null,
            _ => snapshot.Main?.Content,
        };
        return shown is { Layout: IslandLayout.Media } ? shown : null;
    }

    private Size ShowMain(IslandSnapshot snapshot)
    {
        switch (snapshot.Mode)
        {
            case IslandMode.Expanded:
                _panel.Update(snapshot);
                return _main.Content.Show(IslandMode.Expanded, _panel.Root);
            case IslandMode.Notification:
                var notice = snapshot.Notification!;
                if (_notice is null || !_notice.TryUpdate(notice.Content))
                    _notice = new NoticeView(_view, notice.Content);
                return _main.Content.Show((IslandMode.Notification, notice.Key), _notice.Root);
            default:
                if (snapshot.Face is { } face)
                    // Şarkı değişince yeni ad eskisinin yerine zıplamasın, geçiş yapsın.
                    return Show(_main, (snapshot.Main?.Key, snapshot.Main?.Content.Layout == IslandLayout.Media ? snapshot.Main.Content.Title : null), ref _closed, face);
                return Show(_main, snapshot.Main?.Key ?? default, ref _compact, snapshot.Main,
                    () => _view.Compact(snapshot.Main?.Content, snapshot.Main?.ReceivedAt ?? 0));
        }
    }

    private Size ShowMini(IslandSnapshot snapshot, ContentEntry mini)
    {
        _mini.SetTint(mini.Content.Layout == IslandLayout.Media ? _view.ColorOf(mini.Content.Icon) : null);
        return snapshot.MiniFace is { } face
            ? Show(_mini, mini.Key, ref _miniClosed, face)
            : Show(_mini, mini.Key, ref _miniFace, mini, () => _view.Mini(mini.Content, mini.ReceivedAt));
    }

    private Size Show(PillView pill, object identity, ref ClosedView? closed, ClosedFace face)
    {
        bool resized = false;
        if (closed is null || !pill.Content.IsShown(identity) || !closed.TryUpdate(face, out resized))
        {
            closed = new ClosedView(_view, face);
            resized = true;
        }
        return pill.Content.Show(identity, closed.Root, resized);
    }

    /// <summary>Görünüm aynı kalacaksa eldekini kullanır; hap boşuna yeniden kurulmaz.</summary>
    private static Size Show(PillView pill, object identity, ref (ContentEntry? Entry, FrameworkElement? View) face,
        ContentEntry? entry, Func<FrameworkElement> create)
    {
        bool changed = face.View is null || !ContentView.LooksSame(face.Entry, entry);
        if (changed)
            face = (entry, create());
        return pill.Content.Show(identity, face.View!, changed);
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
        _panel.ApplyFrame();
        _main.ApplyFrame();
        _mini.ApplyFrame();
        _shadow.Follow(_main, _mini);
    }

    private void OnSettled()
    {
        if (_snapshot?.Mode == IslandMode.Hidden)
        {
            Hide();
            _shadow.Hide();
        }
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
        _shadow.Place(target);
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
