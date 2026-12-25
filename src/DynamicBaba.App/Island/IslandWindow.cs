using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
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
    public const double IslandWidth = 440;
    public const double IslandHeight = 320;
    private const double TopMargin = 8;
    private const double Gap = 8;
    private const double Center = IslandWidth / 2;

    private readonly IslandAnimator _animator;
    private readonly PillView _main, _mini;
    private IslandSnapshot? _snapshot;

    public IslandWindow()
    {
        Title = "DynamicBaba";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Width = IslandWidth;
        Height = IslandHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _animator = new IslandAnimator(ApplyFrame, OnSettled);
        _main = new PillView(_animator, Center, -ContentView.ClosedHeight);
        _mini = new PillView(_animator, Center, -ContentView.ClosedHeight);
        // Küçük hap altta: ayrılırken ana hapın içinden çıkıyor gibi görünür.
        Content = new Grid { Children = { _mini, _main } };
    }

    public event Action<ContentKey, string>? ActionInvoked;

    public void Apply(IslandSnapshot snapshot)
    {
        _snapshot = snapshot;
        if (snapshot.Mode == IslandMode.Hidden)
        {
            _main.Top.Target = -_main.PillHeight.Target - TopMargin;
            _mini.Top.Target = -ContentView.ClosedHeight - TopMargin;
        }
        else
        {
            if (!IsVisible)
                Show();
            var size = ShowMain(snapshot);
            var mini = snapshot.Mode == IslandMode.Split ? snapshot.Mini : null;
            double miniSize = ContentView.ClosedHeight;
            double mainCenter = mini is null ? Center : Center - (Gap + miniSize) / 2;

            _main.Top.Target = _mini.Top.Target = TopMargin;
            _main.PillWidth.Target = size.Width;
            _main.PillHeight.Target = size.Height;
            _main.CenterX.Target = mainCenter;

            if (mini is not null)
                _mini.Show(mini.Key, ContentView.Mini(mini.Content));
            _mini.PillWidth.Target = _mini.PillHeight.Target = mini is null ? 0 : miniSize;
            _mini.CenterX.Target = mini is null
                ? mainCenter + size.Width / 2 - miniSize / 2
                : mainCenter + size.Width / 2 + Gap + miniSize / 2;
        }
        _animator.Start();
    }

    private Size ShowMain(IslandSnapshot snapshot) => snapshot.Mode switch
    {
        IslandMode.Expanded => _main.Show(IslandMode.Expanded,
            ContentView.Expanded(snapshot, (key, action) => ActionInvoked?.Invoke(key, action))),
        IslandMode.Notification => _main.Show(snapshot.Notification!, ContentView.Notification(snapshot.Notification!.Content)),
        _ => _main.Show(snapshot.Main?.Key ?? default, ContentView.Compact(snapshot.Main?.Content)),
    };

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
        PlaceOnPrimaryMonitor(source.Handle);
    }

    private static void PlaceOnPrimaryMonitor(nint hwnd)
    {
        var (bounds, scale) = NativeMethods.Describe(NativeMethods.PrimaryMonitor());
        var target = IslandPlacement.TopCenter(bounds, scale, IslandWidth, IslandHeight);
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
            Dispatcher.BeginInvoke(() => PlaceOnPrimaryMonitor(hwnd));
        return 0;
    }
}
