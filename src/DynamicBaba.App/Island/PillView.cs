using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Animation;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island;

/// <summary>
/// Tek bir hap. Şekil her karede geometri üzerinden değişir; yerleşim yalnızca içerik değişince
/// hesaplanır. Gölgesi <see cref="ShadowWindow"/> içindedir: burada olsa tıklamayı yutardı.
/// </summary>
public sealed class PillView : Canvas
{
    private static readonly Color Top0 = Color.FromRgb(0x17, 0x17, 0x1A), Bottom0 = Color.FromRgb(0x09, 0x09, 0x0B);
    private static readonly Pen Edge = CreateEdge();

    private readonly IslandTheme _theme;
    private readonly RectangleGeometry _shape = new(), _edge = new();
    private readonly GradientStop _topStop = new(Top0, 0), _bottomStop = new(Bottom0, 1);
    private readonly LinearGradientBrush _fill;
    private readonly Spring _tint;
    private Color _from = Top0, _to = Top0;

    public PillView(IslandAnimator animator, IslandTheme theme, double centerX, double top)
    {
        _theme = theme;
        CenterX = animator.Add(new Spring(centerX, 0.36, 0.80, 0.05));
        Top = animator.Add(new Spring(top, 0.36, 0.84, 0.05));
        PillWidth = animator.Add(new Spring(0, 0.36, 0.78, 0.05));
        PillHeight = animator.Add(new Spring(0, 0.36, 0.80, 0.05));
        _tint = animator.Add(new Spring(1, 0.40, 1, 0.01));
        _fill = new LinearGradientBrush([_topStop, _bottomStop], new Point(0, 0), new Point(0, 1));
        Content = new ContentSwitcher(animator) { Clip = _shape };
        Children.Add(Content);
    }

    public Spring CenterX { get; }
    public Spring Top { get; }
    public Spring PillWidth { get; }
    public Spring PillHeight { get; }

    public ContentSwitcher Content { get; }

    public Rect Bounds => _shape.Rect;

    public double Radius => _shape.RadiusX;

    /// <param name="color">Kapağın rengi; yoksa nötr koyu zemin.</param>
    public void SetTint(CoverColor? color)
    {
        var next = TopShade(color);
        if (next == _to)
            return;
        _from = _topStop.Color;
        _to = next;
        _tint.SnapTo(0);
        _tint.Target = 1;
    }

    internal static Color TopShade(CoverColor? color) => color is { Surface: var s } ? Color.FromRgb(s.R, s.G, s.B) : Top0;

    internal static Color BottomShade(Color top) => Color.FromRgb((byte)(top.R * 0.4), (byte)(top.G * 0.4), (byte)(top.B * 0.4));

    public void ApplyFrame()
    {
        double width = Math.Max(0, PillWidth.Value), height = Math.Max(0, PillHeight.Value);
        double radius = Math.Min(Math.Min(width, height) / 2, _theme.MaxRadius);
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
