using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Masthead.Core.Animation;
using Masthead.Core.Content;

namespace Masthead.App.Island;

/// <summary>
/// Tek bir hap. Şekil her karede geometri üzerinden değişir; yerleşim yalnızca içerik değişince
/// hesaplanır. Gölgesi <see cref="ShadowWindow"/> içindedir: burada olsa tıklamayı yutardı.
/// </summary>
public sealed class PillView : Canvas
{
    private static readonly Pen Edge = CreateEdge();

    private const double DotSize = 5, DotMargin = 4.5;
    private static readonly Brush MicrophoneInk = Ink(0xFF, 0x9F, 0x0A), MutedInk = Ink(0xFF, 0x45, 0x3A);

    private readonly IslandTheme _theme;
    private readonly RectangleGeometry _shape = new(), _edge = new();
    private readonly GradientStop _topStop = new(TopShade(null), 0), _bottomStop = new(BottomShade(TopShade(null)), 1);
    private readonly LinearGradientBrush _fill;
    private readonly Spring _tint;
    private readonly Ellipse _camera = Dot(Ink(0x30, 0xD1, 0x58)), _microphone = Dot(MicrophoneInk);
    private bool _open;
    private Color _from = TopShade(null), _to = TopShade(null);

    public PillView(IslandAnimator animator, IslandTheme theme, double centerX, double top)
    {
        _theme = theme;
        CenterX = animator.Add(new Spring(centerX, 0.36, 0.80, 0.05));
        Top = animator.Add(new Spring(top, 0.36, 0.84, 0.05));
        PillWidth = animator.Add(new Spring(0, 0.36, 0.78, 0.05));
        PillHeight = animator.Add(new Spring(0, 0.36, 0.80, 0.05));
        _tint = animator.Add(new Spring(1, 0.40, 1, 0.01), fades: true);
        _fill = new LinearGradientBrush([_topStop, _bottomStop], new Point(0, 0), new Point(0, 1));
        Content = new ContentSwitcher(animator) { Clip = _shape };
        Children.Add(Content);
        foreach (var dot in new[] { _camera, _microphone })
            Children.Add(dot);
    }

    public Spring CenterX { get; }
    public Spring Top { get; }
    public Spring PillWidth { get; }
    public Spring PillHeight { get; }

    public ContentSwitcher Content { get; }

    public Rect Bounds => _shape.Rect;

    /// <summary>Hapın o anki biçimi; hareket ettikçe değişir.</summary>
    public Geometry Shape => _shape;

    /// <summary>Bu hap ötekinin arkasından çıkar. Saydam temada öteki hapın içinden görünmesin diye oradaki parçası çizilmez.</summary>
    public void HideBehind(PillView front) =>
        Clip = Outside(front.Shape, _theme);

    internal static Geometry Outside(Geometry shape, IslandTheme theme) => new CombinedGeometry(GeometryCombineMode.Exclude,
        new RectangleGeometry(new Rect(-theme.WindowWidth, -theme.WindowHeight, 3 * theme.WindowWidth, 3 * theme.WindowHeight)), shape);

    /// <summary>Kapalı hap yeniden açılacaksa eski içeriği atılır.</summary>
    public ContentSwitcher Fresh()
    {
        if (PillHeight.Target <= 0)
            Content.Clear();
        return Content;
    }

    public double Radius => _shape.RadiusX;

    /// <param name="color">Kapağın rengi; yoksa temanınki.</param>
    public void SetTint(CoverColor? color)
    {
        // Yalnızca zemin saydamlaşır, yazılar değil.
        _fill.Opacity = Looks.Current.Alpha;
        var next = TopShade(color);
        if (next == _to)
            return;
        _from = _topStop.Color;
        _to = next;
        _tint.SnapTo(0);
        _tint.Target = 1;
    }

    /// <summary>Kullanılan mikrofon ve kamera için küçük noktalar; susturulan mikrofonunki kırmızıdır. Kapalıyken sağ uçta, açıkken üstte ortada. Yer kaplamaz, tıklanmaz.</summary>
    public void SetDots(SensorUse uses, bool open)
    {
        _open = open;
        _camera.Visibility = uses.HasFlag(SensorUse.Camera) ? Visibility.Visible : Visibility.Collapsed;
        _microphone.Fill = uses.HasFlag(SensorUse.Muted) ? MutedInk : MicrophoneInk;
        _microphone.Visibility = (uses & (SensorUse.Microphone | SensorUse.Muted)) != 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static SolidColorBrush Ink(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Ellipse Dot(Brush ink) =>
        new() { Width = DotSize, Height = DotSize, Fill = ink, IsHitTestVisible = false, Visibility = Visibility.Collapsed, RenderTransform = new TranslateTransform() };

    private void PlaceDots(Rect pill)
    {
        double apart = _camera.Visibility == Visibility.Visible && _microphone.Visibility == Visibility.Visible ? DotSize * 0.8 : 0;
        foreach (var (dot, offset) in new[] { (_camera, -apart), (_microphone, apart) })
        {
            var at = (TranslateTransform)dot.RenderTransform;
            (at.X, at.Y) = _open ? (CenterX.Value + offset - DotSize / 2, pill.Top + DotMargin)
                : (pill.Right - DotMargin - DotSize, pill.Top + Math.Min(pill.Height, _theme.ClosedHeight) / 2 + offset - DotSize / 2);
        }
    }

    internal static Color TopShade(CoverColor? color) => Looks.Current.Tint(color).Surface.ToColor();

    internal static Color BottomShade(Color top) => Color.FromRgb((byte)(top.R * 0.4), (byte)(top.G * 0.4), (byte)(top.B * 0.4));

    public void ApplyFrame()
    {
        double width = Math.Max(0, PillWidth.Value), height = Math.Max(0, PillHeight.Value);
        double radius = Math.Min(Math.Min(width, height) / 2, Looks.Current.Radius);
        var rect = new Rect(CenterX.Value - width / 2, Top.Value, width, height);
        _shape.RadiusX = _shape.RadiusY = radius;
        _shape.Rect = rect;
        // Çizgi hapın içinde kalsın; dışarı taşan yarı saydam piksel tıklamayı yutardı.
        _edge.RadiusX = _edge.RadiusY = Math.Max(0, radius - 0.5);
        _edge.Rect = width > 1 && height > 1 ? new Rect(rect.X + 0.5, rect.Y + 0.5, width - 1, height - 1) : Rect.Empty;

        var top = Mix(_from, _to, Math.Clamp(_tint.Value, 0, 1));
        if (_topStop.Color != top)
        {
            _topStop.Color = top;
            _bottomStop.Color = BottomShade(top);
        }
        PlaceDots(rect);
        Content.ApplyFrame(CenterX.Value, Top.Value + height / 2, width, height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawGeometry(_fill, null, _shape);
        dc.DrawGeometry(null, Edge, _edge);
    }

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static Pen CreateEdge()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)), 1);
        pen.Freeze();
        return pen;
    }
}
