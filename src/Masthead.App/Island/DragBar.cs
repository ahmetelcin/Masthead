using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Masthead.App.Island;

/// <summary>0–1 arası değer çubuğu. Girdi verilmezse yalnızca gösterir.</summary>
public sealed class DragBar : FrameworkElement
{
    /// <summary>Çizilen değer; <see cref="Smooth"/> ise gerçek değere kayarak yetişir.</summary>
    private static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(DragBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly Duration SlideTime = TimeSpan.FromMilliseconds(140);

    private readonly IslandInput? _input;
    private readonly Core.State.ControlRef _control;
    private double _value;
    private Brush _ink = Brushes.White;

    public DragBar(string name, IslandInput? input = null, Core.State.ControlRef control = default)
    {
        _input = input;
        _control = control;
        Height = 16;
        IsHitTestVisible = input is not null;
        AutomationProperties.SetName(this, name);
    }

    public double Thickness { get; init; } = 4;

    /// <summary>Tuşla adım adım değişen değer zıplamadan aksın.</summary>
    public bool Smooth { get; init; }

    public Brush Ink
    {
        get => _ink;
        set
        {
            if (_ink == value)
                return;
            _ink = value;
            InvalidateVisual();
        }
    }

    private double Knob => _input is null ? 0 : 4;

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
            if (Smooth && IsVisible && !Motion.Reduced)
                BeginAnimation(ShownProperty, new DoubleAnimation(value, SlideTime) { EasingFunction = new QuadraticEase() }.Paced());
            else
            {
                BeginAnimation(ShownProperty, null); // Süren kaydırma yeni değeri ezmesin.
                SetValue(ShownProperty, value);
            }
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // Tıklama alanı.
        double x = Knob + (double)GetValue(ShownProperty) * Math.Max(0, ActualWidth - 2 * Knob);
        double height = Thickness, top = (ActualHeight - height) / 2, radius = height / 2;
        var track = new Rect(0, top, ActualWidth, height);
        // Dolu kısım zeminin yuvarlak köşesine göre kesilir; düşük değerde ezilmiş görünmez.
        dc.DrawRoundedRectangle(ContentView.Track, null, track, radius, radius);
        dc.PushClip(new RectangleGeometry(track, radius, radius));
        dc.DrawRectangle(_ink, null, new Rect(0, top, x, height));
        dc.Pop();
        if (Knob > 0)
            dc.DrawEllipse(_ink, null, new Point(x, ActualHeight / 2), Knob, Knob);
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
