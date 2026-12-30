using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Masthead.App.Island;
using Panel = System.Windows.Controls.Panel;

namespace Masthead.App.Settings;

/// <summary>Kutular sürüklenerek sıralanır; diğerleri kayıp yer açar. Klavyede Ctrl ile yön tuşları.</summary>
internal sealed class SortableTiles : UniformGrid
{
    private const double DragStart = 6;

    private readonly Action<SettingsTile, int> _moved;
    private SettingsTile? _tile;
    private Point _start;
    private bool _dragging;
    private int _to;

    /// <param name="moved">Kutu bırakıldı; sayı yeni sırasıdır.</param>
    public SortableTiles(int columns, Action<SettingsTile, int> moved)
    {
        Columns = columns;
        _moved = moved;
    }

    public bool IsDragging => _dragging;

    public void Set(IEnumerable<SettingsTile> tiles)
    {
        Children.Clear();
        foreach (var tile in tiles)
            Children.Add(tile);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        Press(e.GetPosition(this));
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (e.LeftButton == MouseButtonState.Pressed)
            Drag(e.GetPosition(this));
    }

    public void Press(Point at)
    {
        _start = at;
        var hit = InputHitTest(at) as DependencyObject;
        while (hit is not (null or SettingsTile))
            hit = VisualTreeHelper.GetParent(hit);
        _tile = (SettingsTile?)hit;
    }

    public void Drag(Point at)
    {
        if (_tile is null)
            return;
        var offset = at - _start;
        if (!_dragging)
        {
            if (offset.Length < DragStart)
                return;
            _dragging = true;
            _to = InternalChildren.IndexOf(_tile);
            Panel.SetZIndex(_tile, 1);
        }
        _tile.RenderTransform = new TranslateTransform(offset.X, offset.Y);
        int from = InternalChildren.IndexOf(_tile), to = SlotAt(SlotOf(from) + offset + new Vector(CellWidth / 2, CellHeight / 2));
        if (to == _to)
            return;
        _to = to;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            if (i == from)
                continue;
            int slot = i > from && i <= to ? i - 1 : i < from && i >= to ? i + 1 : i;
            Slide(InternalChildren[i], SlotOf(slot) - SlotOf(i));
        }
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        e.Handled = Release(); // Sürüklenen kutu açılıp kapanmasın.
    }

    /// <returns>Sürükleniyordu; <c>false</c> ise yalnızca tıklamadır.</returns>
    public bool Release()
    {
        if (!_dragging)
        {
            _tile = null;
            return false;
        }
        var (tile, to) = (_tile!, _to);
        Reset();
        tile.ReleaseMouseCapture();
        if (to != InternalChildren.IndexOf(tile))
            _moved(tile, to);
        return true;
    }

    /// <summary>Fare başka pencereye geçti: kutular eski yerine döner.</summary>
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragging)
            Reset();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        int step = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -Columns, Key.Down => Columns, _ => 0 };
        if (step == 0 || Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is not SettingsTile tile)
            return;
        e.Handled = true;
        int to = InternalChildren.IndexOf(tile) + step;
        if (to >= 0 && to < InternalChildren.Count)
            _moved(tile, to);
    }

    private double CellWidth => ActualWidth / Columns;

    private double CellHeight => ActualHeight / Math.Ceiling(InternalChildren.Count / (double)Columns);

    private Point SlotOf(int index) => new(index % Columns * CellWidth, index / Columns * CellHeight);

    private int SlotAt(Point point)
    {
        int column = Math.Clamp((int)(point.X / CellWidth), 0, Columns - 1);
        return Math.Clamp((int)Math.Max(0, point.Y / CellHeight) * Columns + column, 0, InternalChildren.Count - 1);
    }

    private static void Slide(UIElement tile, Vector by)
    {
        if (tile.RenderTransform is not TranslateTransform { IsFrozen: false } move)
            tile.RenderTransform = move = new TranslateTransform();
        var time = Motion.Slide(TimeSpan.FromMilliseconds(160));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(by.X, time) { EasingFunction = ease }.Paced());
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(by.Y, time) { EasingFunction = ease }.Paced());
    }

    private void Reset()
    {
        _dragging = false;
        if (_tile is not null)
            Panel.SetZIndex(_tile, 0);
        _tile = null;
        foreach (UIElement tile in InternalChildren)
            tile.RenderTransform = Transform.Identity;
    }
}
