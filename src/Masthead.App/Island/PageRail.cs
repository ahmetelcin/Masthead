using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Masthead.App.Modules;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>
/// Panelin sağındaki sayfa noktaları; açık sayfanınki uzundur. Tıklanınca o sayfaya geçilir,
/// nokta yukarı aşağı sürüklenince sayfa sırada taşınır.
/// </summary>
public sealed class PageRail : StackPanel
{
    /// <summary>Tıklanan alan; nokta bunun ortasında küçücük durur.</summary>
    private const double ItemWidth = 20, MaxItem = 15;
    private const double Dot = 4, CurrentDot = 11;

    private readonly double _height;
    private readonly Brush _accent;
    private readonly IslandInput _input;
    private readonly List<(Border Box, Border Dot)> _items = [];
    private int _index;

    public PageRail(IslandInput input, double height, Brush accent)
    {
        _accent = accent;
        _input = input;
        _height = height;
        Width = ItemWidth;
        VerticalAlignment = VerticalAlignment.Center;
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
    }

    private double ItemHeight => _items.Count == 0 ? MaxItem : Math.Min(MaxItem, _height / _items.Count);

    public void Update(IslandSnapshot snapshot)
    {
        string[] pages = [.. snapshot.Notification is { } n ? new[] { n.Content.Title } : [], .. snapshot.Contents.Select(c => PageList.Describe(c).Name)];
        _index = snapshot.PageIndex;
        Visibility = pages.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (_items.Count != pages.Length)
            Rebuild(pages.Length);
        for (int i = 0; i < pages.Length; i++)
        {
            var (box, dot) = _items[i];
            dot.Height = i == _index ? CurrentDot : Dot;
            dot.Background = i == _index ? _accent : ContentView.TileFill;
            AutomationProperties.SetName(box, pages[i]);
            box.ToolTip = pages[i];
        }
    }

    private void Rebuild(int count)
    {
        Children.Clear();
        _items.Clear();
        for (int i = 0; i < count; i++)
        {
            var dot = new Border { Width = Dot, CornerRadius = new CornerRadius(Dot / 2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var box = new Border { Child = dot, Background = Brushes.Transparent };
            _items.Add((box, dot));
            Children.Add(box);
        }
        foreach (var (box, _) in _items)
            box.Height = ItemHeight;
    }

    private int IndexAt(MouseEventArgs e) => Math.Clamp((int)(e.GetPosition(this).Y / ItemHeight), 0, _items.Count - 1);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (_items.Count == 0)
            return;
        e.Handled = true;
        if (IndexAt(e) - _index is not 0 and var steps)
            _input.ScrollPage(steps);
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured && _items.Count > 0 && IndexAt(e) - _index is not 0 and var steps)
            _input.MovePage(steps);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
}
