using System.Windows;
using System.Windows.Media;

namespace Masthead.App.Island;

/// <summary>Soldan sağa akan ince çizgi; 0 altta, 1 üstte. Noktalar değişince yalnızca kendisi yeniden çizilir.</summary>
internal sealed class GraphLine : FrameworkElement
{
    private const double Thickness = 1.5;

    private readonly Pen _pen;
    private IReadOnlyList<double> _points = [];

    public GraphLine(Brush color)
    {
        // Sivri köşe takılmada çizgiyi yukarı taşırırdı.
        _pen = new Pen(color, Thickness) { LineJoin = PenLineJoin.Bevel };
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public void Set(IReadOnlyList<double> points)
    {
        if (points.SequenceEqual(_points))
            return;
        _points = points;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (_points.Count < 2 || ActualWidth <= 0)
            return;
        double step = ActualWidth / (_points.Count - 1), room = ActualHeight - Thickness;
        Point At(int i) => new(i * step, Thickness / 2 + (1 - _points[i]) * room);
        var line = new StreamGeometry();
        using (var context = line.Open())
        {
            context.BeginFigure(At(0), isFilled: false, isClosed: false);
            context.PolyLineTo([.. Enumerable.Range(1, _points.Count - 1).Select(At)], isStroked: true, isSmoothJoin: false);
        }
        line.Freeze();
        drawing.DrawGeometry(null, _pen, line);
    }
}
