using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Display;

namespace DynamicBaba.App.Island;

/// <summary>
/// Hapların gölgesi. Yarı saydam pikseller tıklamayı yutmasın diye adanın hemen altında,
/// fareyi tamamen geçiren ayrı bir pencerededir.
/// </summary>
public sealed class ShadowWindow : Window
{
    private readonly Layer _layer = new();

    public ShadowWindow(IslandTheme theme)
    {
        Title = "DynamicBaba gölge";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        Width = theme.WindowWidth;
        Height = theme.WindowHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = _layer;
        Handle = new WindowInteropHelper(this).EnsureHandle();
        nint style = NativeMethods.GetWindowLongPtr(Handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLongPtr(Handle, NativeMethods.GWL_EXSTYLE,
            style | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TRANSPARENT);
    }

    public nint Handle { get; }

    public void Place(PixelRect target) => NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST,
        target.Left, target.Top, target.Width, target.Height, NativeMethods.SWP_NOACTIVATE);

    public void Follow(PillView main, PillView mini)
    {
        _layer.Shadows[0].Set(main.Bounds, main.Radius);
        _layer.Shadows[1].Set(mini.Bounds, mini.Radius);
    }

    private sealed class Layer : FrameworkElement
    {
        public Shadow[] Shadows { get; } = [new(), new()];

        protected override void OnRender(DrawingContext dc)
        {
            foreach (var shadow in Shadows)
                shadow.Draw(dc);
        }
    }

    /// <summary>İç içe ince halkalar: yazılımsal çizimde bulanıklık efektinden çok daha ucuz.</summary>
    private sealed class Shadow
    {
        private const int Rings = 7;
        private const double Step = 2, Drop = 4;
        private static readonly Brush Ink = CreateInk();

        private readonly RectangleGeometry[] _rings = [.. Enumerable.Range(0, Rings).Select(_ => new RectangleGeometry())];
        private Rect _bounds;

        public void Set(Rect bounds, double radius)
        {
            if (_bounds == bounds)
                return;
            _bounds = bounds;
            for (int i = 0; i < Rings; i++)
            {
                double grow = i * Step;
                _rings[i].Rect = bounds is { Width: > 2, Height: > 2 }
                    ? new Rect(bounds.X - grow, Math.Max(0, bounds.Y + Drop - grow), bounds.Width + 2 * grow, bounds.Height + 2 * grow) : Rect.Empty;
                _rings[i].RadiusX = _rings[i].RadiusY = radius + grow;
            }
        }

        public void Draw(DrawingContext dc)
        {
            foreach (var ring in _rings)
                dc.DrawGeometry(Ink, null, ring);
        }

        private static SolidColorBrush CreateInk()
        {
            var brush = new SolidColorBrush(Color.FromArgb(0x0E, 0, 0, 0));
            brush.Freeze();
            return brush;
        }
    }
}
