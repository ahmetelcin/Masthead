using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Masthead.App.Island;

/// <summary>Tekerlekle kaydırılan uzun yazı; sağındaki ince çizgi nerede olunduğunu gösterir.</summary>
public sealed class LongText : Grid
{
    private const double Step = 48, ThumbWidth = 3, MinThumb = 18;

    private readonly TextBlock _text;
    private readonly ScrollViewer _scroll;
    private readonly Border _thumb = new() { Width = ThumbWidth, CornerRadius = new CornerRadius(ThumbWidth / 2), Background = ContentView.Secondary, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };

    public LongText(ContentView view, double width, double maxHeight)
    {
        Width = width;
        MaxHeight = maxHeight;
        // Satır aralarında da tekerlek buraya gelsin.
        Background = Brushes.Transparent;
        _text = view.Text(12, Brushes.White, FontWeights.Normal);
        _text.MaxWidth = width;
        _text.TextWrapping = TextWrapping.Wrap;
        _text.TextTrimming = TextTrimming.None;
        _text.LineHeight = 17;
        _text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        _text.VerticalAlignment = VerticalAlignment.Top;
        _text.Margin = new Thickness(0, 0, ThumbWidth + 7, 0);
        _scroll = new ScrollViewer { Content = _text, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        _scroll.ScrollChanged += (_, _) => PlaceThumb();
        Children.Add(_scroll);
        Children.Add(_thumb);
    }

    public void Set(string text)
    {
        if (_text.Text == text)
            return;
        // Yazılmakta olan yanıt uzarken okunan yer kaymaz; başka bir yazı baştan başlar.
        if (_text.Text.Length > 0 && !text.StartsWith(_text.Text, StringComparison.Ordinal))
            _scroll.ScrollToTop();
        _text.Text = text;
    }

    /// <returns>Yazı sığıyorsa <c>false</c>: tekerlek kaydıracak bir şey bulamadı.</returns>
    public bool Wheel(int delta)
    {
        if (_scroll.ScrollableHeight <= 0)
            return false;
        _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset - delta / (double)Mouse.MouseWheelDeltaForOneLine * Step);
        return true;
    }

    private void PlaceThumb()
    {
        _thumb.Visibility = _scroll.ScrollableHeight > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_scroll.ScrollableHeight <= 0)
            return;
        double height = _scroll.ViewportHeight, thumb = Math.Max(MinThumb, height * height / _scroll.ExtentHeight);
        _thumb.Height = thumb;
        _thumb.Margin = new Thickness(0, (height - thumb) * _scroll.VerticalOffset / _scroll.ScrollableHeight, 0, 0);
    }
}
