using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island;

/// <summary>Açık panelin bir sayfası: tek içerik ve altta sayfa noktaları.</summary>
public sealed class PageView
{
    private static readonly Thickness Padding = new(20, 16, 20, 18);

    private readonly ContentView _view;
    private readonly IslandInput _input;
    private readonly StackPanel _stack, _dots;
    private ContentRow? _row;

    public PageView(ContentView view, IslandInput input, IslandSnapshot snapshot)
    {
        _view = view;
        _input = input;
        _dots = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 12, 0, -6),
        };
        _stack = new StackPanel { Width = view.Theme.ExpandedWidth, Children = { _dots } };
        Root = ContentView.Root(_stack, Padding);
        Id = IdOf(snapshot);
        Update(snapshot);
    }

    public object Id { get; }

    public FrameworkElement Root { get; }

    public bool Fits { get; private set; } = true;

    public static object IdOf(IslandSnapshot snapshot) => (IslandMode.Expanded, snapshot.ShowsNotificationPage, snapshot.Page?.Key);

    /// <returns>Sayfanın boyutu değişmiş olabilir.</returns>
    public bool Update(IslandSnapshot snapshot)
    {
        bool resized = UpdateDots(snapshot.PageCount, snapshot.PageIndex);
        if (snapshot.Page is { } page)
        {
            if (_row is not null && _row.TryUpdate(page, out bool rowResized))
            {
                resized |= rowResized;
            }
            else
            {
                if (_row is not null)
                    _stack.Children.Remove(_row);
                _row = new ContentRow(page, _view, _input);
                if (!snapshot.ShowsNotificationPage)
                    PageDrag.Attach(_row.Header, _input);
                _stack.Children.Insert(0, _row);
                resized = true;
            }
        }
        if (!resized)
            return false;
        Invalidate(_stack);
        Root.InvalidateMeasure();
        Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Fits = Root.DesiredSize.Height <= _view.Theme.WindowHeight - _view.Theme.TopMargin;
        return true;
    }

    private bool UpdateDots(int count, int current)
    {
        bool resized = _dots.Children.Count != count;
        while (_dots.Children.Count < count)
            _dots.Children.Add(new Ellipse { Width = 5, Height = 5, Margin = new Thickness(3, 0, 3, 0) });
        if (_dots.Children.Count > count)
            _dots.Children.RemoveRange(count, _dots.Children.Count - count);
        for (int i = 0; i < count; i++)
            ((Ellipse)_dots.Children[i]).Fill = i == current ? Brushes.White : ContentView.Track;
        _dots.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        return resized;
    }

    /// <summary>Yeni boyut hemen gerekiyor; WPF ise değişikliği üst öğelere ancak sonraki yerleşimde taşır.</summary>
    private static void Invalidate(Panel panel)
    {
        panel.InvalidateMeasure();
        foreach (var child in panel.Children.OfType<Panel>())
            Invalidate(child);
        foreach (var button in panel.Children.OfType<ActionButton>())
        {
            button.InvalidateMeasure();
            if (button.Content is Panel content)
                Invalidate(content);
        }
    }
}
