using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island;

/// <summary>
/// Panelin sağındaki sayfa simgeleri. Tıklanınca o sayfaya geçilir; simge yukarı aşağı sürüklenince
/// sayfa sırada taşınır.
/// </summary>
public sealed class PageRail : StackPanel
{
    private const double ItemWidth = 26, MaxItem = 25;

    private readonly ContentView _view;
    private readonly IslandInput _input;
    private readonly double _height;
    private readonly List<(Border Box, IconBox Icon)> _items = [];
    private int _index;

    public PageRail(ContentView view, IslandInput input, double height)
    {
        _view = view;
        _input = input;
        _height = height;
        Width = ItemWidth;
        VerticalAlignment = VerticalAlignment.Center;
        Background = Brushes.Transparent; // Aradaki boşluk da tutulabilsin.
        Cursor = Cursors.Hand;
    }

    private double ItemHeight => _items.Count == 0 ? MaxItem : Math.Min(MaxItem, _height / _items.Count);

    public void Update(IslandSnapshot snapshot)
    {
        var contents = snapshot.Contents.Select(c => c.Content);
        if (snapshot.Notification is { } n)
            contents = contents.Prepend(n.Content);
        var pages = contents.ToArray();
        _index = snapshot.PageIndex;
        Visibility = pages.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (_items.Count != pages.Length)
            Rebuild(pages.Length);
        for (int i = 0; i < pages.Length; i++)
        {
            bool current = i == _index;
            var (box, icon) = _items[i];
            box.Background = current ? ContentView.TileFill : Brushes.Transparent;
            icon.Set(pages[i].Icon ?? new IslandIcon("\uE7C3"), current ? Brushes.White : ContentView.Secondary);
            icon.Opacity = current || pages[i].Icon?.Png is null ? 1 : 0.6;
            AutomationProperties.SetName(box, pages[i].Title);
        }
    }

    private void Rebuild(int count)
    {
        Children.Clear();
        _items.Clear();
        for (int i = 0; i < count; i++)
        {
            var icon = new IconBox(_view, 14);
            var box = new Border { Child = icon, CornerRadius = new CornerRadius(8) };
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            _items.Add((box, icon));
            Children.Add(box);
        }
        foreach (var (box, _) in _items)
        {
            box.Height = ItemHeight - 2;
            box.Margin = new Thickness(0, 1, 0, 1);
        }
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
