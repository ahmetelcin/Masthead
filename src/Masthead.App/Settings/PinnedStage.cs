using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Layout;

namespace Masthead.App.Settings;

/// <summary>
/// Sayfa kaydırılırken üstte kalan önizleme. Sayfada kapladığı yer değişmez, yalnızca içindeki kayar ve küçülür: kaydırma
/// çubuğu oynamaz. Zemini saydam olduğu için, altındaki kardeşlerin arkasından geçen kısmı kırpılır.
/// </summary>
internal sealed class PinnedStage : Grid
{
    private const double Gap = 8;

    private readonly Border _stage;
    private readonly double _full, _small;
    private readonly TranslateTransform _move = new();
    private ScrollViewer? _scroll;
    private Panel? _page;

    public PinnedStage(UIElement child, double full, double small)
    {
        (_full, _small) = (full, small);
        _stage = SettingsParts.Stage(child, full);
        Margin = _stage.Margin;
        _stage.Margin = default;
        _stage.VerticalAlignment = VerticalAlignment.Top;
        _stage.RenderTransform = _move;
        Height = full;
        Children.Add(_stage);
        Loaded += (_, _) =>
        {
            _page = Parent as Panel;
            DependencyObject? up = this;
            while (up is not null and not ScrollViewer)
                up = VisualTreeHelper.GetParent(up);
            _scroll = up as ScrollViewer;
            if (_scroll is null || _page is null)
                return;
            SetZIndex(this, 1);
            _scroll.ScrollChanged += OnScroll;
            _page.RequestBringIntoView += OnBringIntoView;
            Place();
        };
        Unloaded += (_, _) =>
        {
            _scroll?.ScrollChanged -= OnScroll;
            _page?.RequestBringIntoView -= OnBringIntoView;
        };
    }

    private void OnScroll(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource == _scroll)
            Place();
    }

    /// <summary>Yeri kaydırılan içeriğe göredir.</summary>
    private PinnedPart Part => new(TopOf(this), _full, _small);

    private double TopOf(UIElement element) => element.TranslatePoint(default, (UIElement)_scroll!.Content).Y;

    private void Place()
    {
        // Yeniden kurulan sayfada eskisi son bir kez haber alabilir.
        if (_scroll?.Content is not Visual content || !content.IsAncestorOf(this))
            return;
        var (shift, height) = Part.At(_scroll.VerticalOffset);
        _move.Y = shift;
        _stage.Height = height;
        double end = TopOf(this) + shift + height + Gap;
        for (int i = _page!.Children.IndexOf(this) + 1; i < _page.Children.Count; i++)
        {
            var below = _page.Children[i];
            double hidden = end - TopOf(below);
            // Kutuların gölgesi ve sürüklenen kutu yanlardan taşabilir; yalnızca üstten kırpılır.
            below.Clip = shift > 0 && hidden > 0 ? new RectangleGeometry(new Rect(-1000, hidden, 4000, 100000)) : null;
        }
    }

    private void OnBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        if (e.TargetObject is not UIElement target || IsAncestorOf(target) || !_page!.IsAncestorOf(target) || TopOf(target) < TopOf(this))
            return;
        if (Part.Reveal(_scroll!.VerticalOffset, TopOf(target), Gap) is not { } offset)
            return;
        e.Handled = true;
        _scroll.ScrollToVerticalOffset(offset);
    }
}
