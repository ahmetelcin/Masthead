using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Masthead.App.Island;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.App.Settings;

/// <summary>
/// Ana ekranın ızgarası: kart sürüklenerek taşınır, sağ alt köşesinden çekilerek boyu değişir.
/// Klavyede Ctrl ve yön tuşları taşır, Shift ve yön tuşları boyutlandırır, Delete kaldırır.
/// </summary>
internal sealed class HomeGrid : Canvas
{
    private const double Gap = 7, RowHeight = 62, DragStart = 5, HandleSide = 22;
    private const int VisibleRows = 3;

    private readonly double _unit;
    private readonly Dictionary<ContentKey, Button> _tiles = [];
    private IReadOnlyList<HomeTile> _shown = [];
    private CardSlot[] _slots = [];
    private (HomeTile Tile, Point From, bool Resizing)? _held;
    private bool _dragging;
    private IReadOnlyList<HomeTile> _next = [];

    public HomeGrid(double width)
    {
        Width = width;
        Background = Brushes.Transparent;
        _unit = (width - (HomeLayout.Columns - 1) * Gap) / HomeLayout.Columns;
    }

    public bool IsDragging => _dragging;

    /// <summary>Kart seçildi.</summary>
    public event Action<ContentKey>? Selected;

    /// <summary>Kartın yeni sırası.</summary>
    public event Action<ContentKey, int>? Moved;

    public event Action<ContentKey, int, int>? Resized;

    public event Action<ContentKey>? Removed;

    public void Set(IReadOnlyList<HomeTile> tiles, ContentKey? selected, Func<ContentKey, (string Name, string Glyph)> describe)
    {
        var focused = _tiles.FirstOrDefault(t => t.Value.IsKeyboardFocused).Key;
        Children.Clear();
        _tiles.Clear();
        (_shown, _held, _dragging) = (tiles, null, false);
        _slots = HomeLayout.Arrange(tiles);
        for (int i = 0; i < tiles.Count; i++)
        {
            var (name, glyph) = describe(tiles[i].Page);
            var tile = _tiles[tiles[i].Page] = Create(tiles[i], name, glyph, tiles[i].Page == selected);
            Children.Add(tile);
            Place(tile, _slots[i], slide: false);
        }
        int rows = Fit(_slots);
        if (rows > VisibleRows)
        {
            double y = VisibleRows * (RowHeight + Gap) - Gap / 2;
            Children.Insert(0, new Line { X2 = Width, Y1 = y, Y2 = y, Stroke = Brushes.White, Opacity = 0.35, StrokeThickness = 1, StrokeDashArray = [4, 3], IsHitTestVisible = false });
        }
        if (focused != default && _tiles.TryGetValue(focused, out var again))
            again.Focus();
    }

    /// <summary>Kartlar alttaki düğmelerin üstüne taşmasın.</summary>
    private int Fit(CardSlot[] slots)
    {
        int rows = Math.Max(VisibleRows, HomeLayout.RowsOf(slots));
        Height = rows * (RowHeight + Gap) - Gap;
        return rows;
    }

    private Button Create(HomeTile tile, string name, string glyph, bool selected)
    {
        var icon = new TextBlock { Text = glyph, FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
        var handle = new TextBlock { Text = "\uE73F", FontSize = 9, Opacity = 0.7, Width = HandleSide, Height = HandleSide, Background = Brushes.Transparent, Padding = new Thickness(6, 7, 0, 0), Cursor = Cursors.SizeNWSE, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        handle.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
        var content = new Grid
        {
            Children =
            {
                new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { icon, new TextBlock { Text = name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8, 4, 8, 0) } } },
                handle,
            },
        };
        // Kaldırma düğmesi yalnızca seçili kartta; sürüklerken yanlışlıkla basılmasın.
        var remove = new TextBlock { Text = "\uE711", FontSize = 10, Width = HandleSide, Height = HandleSide, Background = Brushes.Transparent, Padding = new Thickness(6), Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        remove.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
        if (selected)
            content.Children.Add(remove);
        var button = new Button { Content = content, Cursor = Cursors.SizeAll };
        button.SetResourceReference(StyleProperty, selected ? "GridTileSelected" : "GridTile");
        AutomationProperties.SetName(button, Texts.Format("homes.tile", ("name", name), ("width", tile.Width), ("height", tile.Height)));
        button.Click += (_, _) => Selected?.Invoke(tile.Page);
        button.PreviewMouseLeftButtonDown += (_, e) =>
        {
            // Pencere taşınmasın; tıklama bırakınca sayılır.
            e.Handled = true;
            if (selected && remove.IsMouseOver)
            {
                Removed?.Invoke(tile.Page);
                return;
            }
            Press(tile.Page, e.GetPosition(this), handle.IsMouseOver);
            button.Focus();
            button.CaptureMouse();
        };
        button.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                Drag(e.GetPosition(this));
        };
        button.PreviewMouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Release();
        };
        button.LostMouseCapture += (_, _) => Cancel();
        button.PreviewKeyDown += (_, e) => e.Handled = OnTileKey(tile, e.Key);
        return button;
    }

    public void Press(ContentKey page, Point at, bool resizing) => _held = (_shown.First(t => t.Page == page), at, resizing);

    public void Drag(Point at)
    {
        if (_held is not var (tile, from, resizing))
            return;
        var moved = at - from;
        if (!_dragging && moved.Length < DragStart)
            return;
        int index = _shown.ToList().IndexOf(tile);
        var button = _tiles[tile.Page];
        if (!_dragging)
        {
            _dragging = true;
            _next = _shown;
            SetZIndex(button, 1);
        }
        var start = Area(_slots[index]);
        if (resizing)
        {
            // Kart fareyi izler, komşuları en yakın boya göre yer açar.
            button.BeginAnimation(WidthProperty, null);
            button.BeginAnimation(HeightProperty, null);
            button.Width = Math.Clamp(start.Width + moved.X, _unit * HomeLayout.MinWidth(tile.Page), Width - start.X);
            button.Height = Math.Clamp(start.Height + moved.Y, RowHeight, HomeLayout.MaxHeight * (RowHeight + Gap) - Gap);
            var size = HomeLayout.Clamp(tile with { Width = Units(button.Width, _unit), Height = Units(button.Height, RowHeight) });
            Preview([.. _shown.Select(t => t.Page == tile.Page ? size : t)], tile.Page);
            return;
        }
        SetLeftTop(button, new Point(start.X + moved.X, start.Y + moved.Y));
        var centre = new Point(start.X + moved.X + start.Width / 2, start.Y + moved.Y + start.Height / 2);
        // Hangi sırada olsa farenin altına en yakın düşerdi?
        var others = _shown.Where(t => t.Page != tile.Page).ToArray();
        var best = Enumerable.Range(0, _shown.Count).Select(i => (HomeTile[])[.. others[..i], tile, .. others[i..]])
            .MinBy(order => (Centre(Area(HomeLayout.Arrange(order)[Array.IndexOf(order, tile)])) - centre).LengthSquared)!;
        Preview(best, tile.Page);
    }

    public void Release()
    {
        if (_held is not var (tile, _, resizing))
            return;
        bool dragged = _dragging;
        var next = _next;
        (_held, _dragging) = (null, false);
        _tiles[tile.Page].ReleaseMouseCapture();
        if (!dragged)
        {
            Selected?.Invoke(tile.Page);
            return;
        }
        var changed = next.First(t => t.Page == tile.Page);
        if (resizing && changed != tile)
            Resized?.Invoke(tile.Page, changed.Width, changed.Height);
        else if (!resizing && !next.SequenceEqual(_shown))
            Moved?.Invoke(tile.Page, next.ToList().IndexOf(changed));
        else
            Restore();
    }

    /// <summary>Fare başka pencereye geçti: kartlar eski yerine döner.</summary>
    private void Cancel()
    {
        if (_held is null)
            return;
        (_held, _dragging) = (null, false);
        Restore();
    }

    private void Restore()
    {
        Fit(_slots);
        for (int i = 0; i < _shown.Count; i++)
        {
            SetZIndex(_tiles[_shown[i].Page], 0);
            Place(_tiles[_shown[i].Page], _slots[i], slide: true);
        }
    }

    private void Preview(IReadOnlyList<HomeTile> next, ContentKey held)
    {
        if (next.SequenceEqual(_next))
            return;
        _next = next;
        var slots = HomeLayout.Arrange(next);
        Fit(slots);
        for (int i = 0; i < next.Count; i++)
        {
            if (next[i].Page != held)
                Place(_tiles[next[i].Page], slots[i], slide: true);
        }
    }

    private bool OnTileKey(HomeTile tile, Key key)
    {
        if (key == Key.Delete)
        {
            Removed?.Invoke(tile.Page);
            return true;
        }
        var (x, y) = key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
        if ((x, y) == (0, 0))
            return false;
        if (Keyboard.Modifiers == ModifierKeys.Control)
            Moved?.Invoke(tile.Page, Math.Clamp(_shown.ToList().IndexOf(tile) + x + y, 0, _shown.Count - 1));
        else if (Keyboard.Modifiers == ModifierKeys.Shift)
            Resized?.Invoke(tile.Page, tile.Width + x, tile.Height + y);
        else
            return false;
        return true;
    }

    private static int Units(double length, double unit) => (int)Math.Round((length + Gap) / (unit + Gap));

    private Rect Area(CardSlot slot) => new(slot.Column * (_unit + Gap), slot.Row * (RowHeight + Gap),
        slot.Width * (_unit + Gap) - Gap, slot.Height * (RowHeight + Gap) - Gap);

    private static Point Centre(Rect area) => new(area.X + area.Width / 2, area.Y + area.Height / 2);

    private void Place(Button tile, CardSlot slot, bool slide)
    {
        var area = Area(slot);
        foreach (var (property, value) in new[] { (LeftProperty, area.X), (TopProperty, area.Y), (WidthProperty, area.Width), (HeightProperty, area.Height) })
        {
            if (!slide || Motion.Reduced)
            {
                tile.BeginAnimation(property, null);
                tile.SetValue(property, value);
                continue;
            }
            tile.BeginAnimation(property, new DoubleAnimation((double)tile.GetValue(property), value, TimeSpan.FromMilliseconds(160))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }.Paced());
        }
    }

    private static void SetLeftTop(Button tile, Point at)
    {
        tile.BeginAnimation(LeftProperty, null);
        tile.BeginAnimation(TopProperty, null);
        SetLeft(tile, at.X);
        SetTop(tile, at.Y);
    }
}
