using System.Windows;
using System.Windows.Input;

namespace DynamicBaba.App.Island;

/// <summary>Sayfanın başlığını sağa sola sürükleyerek sayfayı sıralar. Sıra sürüklerken değişir, noktalardan izlenir.</summary>
public sealed class PageDrag
{
    /// <summary>Bir sıra için gereken yol; tıklarken elin kayması sayfayı taşımasın.</summary>
    private const double StepWidth = 48;

    private readonly FrameworkElement _handle;
    private readonly IslandInput _input;
    private double? _startX;
    private int _moved;

    private PageDrag(FrameworkElement handle, IslandInput input)
    {
        _handle = handle;
        _input = input;
        handle.Cursor = Cursors.SizeWE;
        handle.MouseLeftButtonDown += (_, e) =>
        {
            if (!handle.CaptureMouse())
                return;
            // Konum pencereye göre: başlık yerleşim değişince kayabilir.
            _startX = X(e);
            _moved = 0;
            e.Handled = true;
        };
        handle.MouseMove += (_, e) => Follow(e);
        handle.MouseLeftButtonUp += (_, _) => handle.ReleaseMouseCapture();
        handle.LostMouseCapture += (_, _) => _startX = null;
    }

    public static void Attach(FrameworkElement handle, IslandInput input) => _ = new PageDrag(handle, input);

    private double X(MouseEventArgs e) => e.GetPosition(Window.GetWindow(_handle)).X;

    private void Follow(MouseEventArgs e)
    {
        if (_startX is not { } start)
            return;
        int steps = (int)((X(e) - start) / StepWidth) - _moved;
        if (steps != 0)
            _moved += _input.MovePage(steps);
    }
}
