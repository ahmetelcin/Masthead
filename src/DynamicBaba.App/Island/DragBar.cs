using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicBaba.App.Island;

/// <summary>0–1 arası değer çubuğu. Girdi verilmezse yalnızca gösterir.</summary>
public sealed class DragBar : FrameworkElement
{
    private const double Knob = 5, Thickness = 4;

    private readonly IslandInput? _input;
    private readonly Core.State.ControlRef _control;
    private double _value;

    public DragBar(string name, IslandInput? input = null, Core.State.ControlRef control = default)
    {
        _input = input;
        _control = control;
        Height = 16;
        IsHitTestVisible = input is not null;
        AutomationProperties.SetName(this, name);
    }

    /// <summary>Kullanıcı sürüklerken gösterilen değer değişti.</summary>
    public event Action<double>? Dragged;

    public bool IsDragging { get; private set; }

    public double Value
    {
        get => _value;
        set
        {
            if (_value == value)
                return;
            _value = value;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double y = ActualHeight / 2, x = Knob + _value * Math.Max(0, ActualWidth - 2 * Knob);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // Tıklama alanı.
        dc.DrawRoundedRectangle(ContentView.Track, null, new Rect(0, y - Thickness / 2, ActualWidth, Thickness), 2, 2);
        dc.DrawRoundedRectangle(Brushes.White, null, new Rect(0, y - Thickness / 2, _input is null ? _value * ActualWidth : x, Thickness), 2, 2);
        if (_input is not null)
            dc.DrawEllipse(Brushes.White, null, new Point(x, y), Knob, Knob);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (_input is null || !_input.BeginDrag(_control))
            return;
        e.Handled = true;
        IsDragging = true;
        if (CaptureMouse())
            Follow(e);
        else
            Cancel();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsDragging)
            Follow(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsDragging)
            return;
        e.Handled = true;
        Follow(e);
        IsDragging = false; // Aşağıda fare bırakılırken iptal sayılmasın.
        _input!.EndDrag(_value);
        ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        if (IsDragging)
            Cancel();
    }

    private void Cancel()
    {
        IsDragging = false;
        _input!.CancelDrag();
    }

    private void Follow(MouseEventArgs e)
    {
        double width = ActualWidth - 2 * Knob;
        Value = width > 0 ? Math.Clamp((e.GetPosition(this).X - Knob) / width, 0, 1) : 0;
        Dragged?.Invoke(_value);
        _input!.MoveDrag(_value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(DragBar bar) : FrameworkElementAutomationPeer(bar), IRangeValueProvider
    {
        public bool IsReadOnly => bar._input is null;
        public double Value => bar._value;
        public double Minimum => 0;
        public double Maximum => 1;
        public double SmallChange => 0.01;
        public double LargeChange => 0.1;

        public void SetValue(double value)
        {
            if (double.IsFinite(value) && bar._input is { } input && input.BeginDrag(bar._control))
                input.EndDrag(Math.Clamp(value, 0, 1));
        }

        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);

        protected override AutomationControlType GetAutomationControlTypeCore() =>
            IsReadOnly ? AutomationControlType.ProgressBar : AutomationControlType.Slider;

        protected override string GetClassNameCore() => nameof(DragBar);
    }
}
