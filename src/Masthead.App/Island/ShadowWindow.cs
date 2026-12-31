using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Masthead.App.Platform;
using Masthead.Core.Display;

namespace Masthead.App.Island;

/// <summary>
/// Hapların gölgesi ve kapalı adanın söz hapı. Yarı saydam pikseller tıklamayı yutmasın diye adanın hemen altında,
/// fareyi tamamen geçiren ayrı bir pencerededir.
/// </summary>
public sealed class ShadowWindow : Window
{
    private readonly Layer _layer;

    /// <param name="lyric">Fareyi hiç engellememesi için burada duran söz hapı.</param>
    /// <param name="main">Ötekilerin gölgesi saydam ana hapın içinden görünmez.</param>
    public ShadowWindow(IslandTheme theme, PillView main, PillView lyric)
    {
        _layer = new Layer(PillView.Outside(main.Shape, theme));
        Title = "Masthead shadow";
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
        Content = new System.Windows.Controls.Grid { Children = { _layer, lyric } };
        Handle = new WindowInteropHelper(this).EnsureHandle();
        nint style = NativeMethods.GetWindowLongPtr(Handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLongPtr(Handle, NativeMethods.GWL_EXSTYLE,
            style | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TRANSPARENT);
    }

    public nint Handle { get; }

    public void Place(PixelRect target) => NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST,
        target.Left, target.Top, target.Width, target.Height, NativeMethods.SWP_NOACTIVATE);

    public void Follow(params ReadOnlySpan<PillView> pills)
    {
        for (int i = 0; i < pills.Length; i++)
            _layer.Shadows[i].Set(Quality.Current.Shadow ? pills[i].Bounds : default, pills[i].Radius);
    }

    private sealed class Layer(Geometry outside) : FrameworkElement
    {
        // Her hap için bir tane.
        public Shadow[] Shadows { get; } = [new(), new(), new(), new(), new()];

        protected override void OnRender(DrawingContext dc)
        {
            // İlki ana hapın.
            Shadows[0].Draw(dc);
            dc.PushClip(outside);
            foreach (var shadow in Shadows.AsSpan(1))
                shadow.Draw(dc);
            dc.Pop();
        }
    }

    /// <summary>İç içe ince halkalar: yazılımsal çizimde bulanıklık efektinden çok daha ucuz.</summary>
    private sealed class Shadow
    {
        private const int Rings = 7;
        private const double Step = 2, Drop = 4;
        private static readonly Brush Ink = CreateInk();

        private readonly RectangleGeometry[] _rings = [.. Enumerable.Range(0, Rings).Select(_ => new RectangleGeometry())];
        private (Rect, double) _drawn;

        public void Set(Rect bounds, double radius)
        {
            if (_drawn == (bounds, radius))
                return;
            _drawn = (bounds, radius);
            for (int i = 0; i < Rings; i++)
            {
                double grow = i * Step;
                // Ada yukarı çıkarken gölge ekranın tepesinde asılı kalmaz, onunla birlikte çıkar.
                double top = Math.Max(0, bounds.Y + Drop - grow), bottom = bounds.Y + bounds.Height + Drop + grow;
                _rings[i].Rect = bounds is { Width: > 2, Height: > 2 } && bottom > top
                    ? new Rect(bounds.X - grow, top, bounds.Width + 2 * grow, bottom - top) : Rect.Empty;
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
