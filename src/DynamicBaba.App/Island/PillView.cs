using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Animation;

namespace DynamicBaba.App.Island;

/// <summary>
/// Tek bir siyah hap. Şekil her karede geometri üzerinden değişir; yerleşim yalnızca içerik
/// değişince hesaplanır. Gölgesi bilerek yok: yarı saydam pikseller tıklamayı yutardı.
/// </summary>
public sealed class PillView : Canvas
{
    private const double MaxRadius = 26;

    private sealed record Layer(object Identity, Border Host, Spring Opacity, TranslateTransform Offset);

    private readonly IslandAnimator _animator;
    private readonly RectangleGeometry _shape = new();
    private readonly Canvas _content = new();
    private readonly List<Layer> _layers = [];

    public PillView(IslandAnimator animator, double centerX, double top)
    {
        _animator = animator;
        CenterX = animator.Add(new Spring(centerX, 0.40, 0.78, 0.05));
        Top = animator.Add(new Spring(top, 0.40, 0.82, 0.05));
        PillWidth = animator.Add(new Spring(0, 0.40, 0.74, 0.05));
        PillHeight = animator.Add(new Spring(0, 0.40, 0.78, 0.05));
        _content.Clip = _shape;
        Children.Add(_content);
    }

    public Spring CenterX { get; }
    public Spring Top { get; }
    public Spring PillWidth { get; }
    public Spring PillHeight { get; }

    /// <summary>
    /// İçeriği gösterir ve kapladığı boyutu döndürür. Kimlik aynıysa yerinde günceller,
    /// değiştiyse eskisiyle yenisini çapraz geçirir.
    /// </summary>
    /// <param name="resized">Aynı görünüm yeniden gösteriliyorsa boyutunun değişmiş olabileceği.</param>
    public Size Show(object identity, FrameworkElement view, bool resized = true)
    {
        var layer = _layers.Count > 0 && _layers[^1].Identity.Equals(identity) ? _layers[^1] : null;
        if (layer is null)
        {
            foreach (var old in _layers)
            {
                old.Opacity.Target = 0;
                old.Host.IsHitTestVisible = false;
            }
            var offset = new TranslateTransform();
            layer = new Layer(identity, new Border { RenderTransform = offset, Opacity = 0 },
                _animator.Add(new Spring(0, 0.28, 1, 0.004) { Target = 1 }), offset);
            _layers.Add(layer);
            _content.Children.Add(layer.Host);
        }

        var host = layer.Host;
        if (host.Child == view && !resized)
            return new Size(host.Width, host.Height);
        // Aynı görünüm solmakta olan katmanda kalmış olabilir; iki yerde birden duramaz.
        if (view.Parent is Border previous && previous != host)
            previous.Child = null;
        host.Child = view;
        host.Width = host.Height = double.NaN;
        host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        // Çift sayı: merkezlenince metin yarım piksele düşüp bulanıklaşmaz.
        host.Width = 2 * Math.Ceiling(host.DesiredSize.Width / 2);
        host.Height = 2 * Math.Ceiling(host.DesiredSize.Height / 2);
        return new Size(host.Width, host.Height);
    }

    public void ApplyFrame()
    {
        double width = Math.Max(0, PillWidth.Value);
        double height = Math.Max(0, PillHeight.Value);
        double radius = Math.Min(Math.Min(width, height) / 2, MaxRadius);
        _shape.RadiusX = _shape.RadiusY = radius;
        _shape.Rect = new Rect(CenterX.Value - width / 2, Top.Value, width, height);

        for (int i = _layers.Count - 1; i >= 0; i--)
        {
            var layer = _layers[i];
            if (layer.Opacity is { IsSettled: true, Value: 0 })
            {
                _animator.Remove(layer.Opacity);
                _content.Children.Remove(layer.Host);
                _layers.RemoveAt(i);
                continue;
            }
            layer.Host.Opacity = Math.Clamp(layer.Opacity.Value, 0, 1);
            layer.Offset.X = CenterX.Value - layer.Host.Width / 2;
            layer.Offset.Y = Top.Value + (height - layer.Host.Height) / 2;
        }
    }

    protected override void OnRender(DrawingContext dc) => dc.DrawGeometry(Brushes.Black, null, _shape);
}
