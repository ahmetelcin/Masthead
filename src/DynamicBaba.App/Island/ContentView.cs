using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using DynamicBaba.App.Logging;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Display;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island;

/// <summary>Ortak içerik modelini adanın şablonlarıyla çizer.</summary>
public sealed class ContentView(IslandTheme theme, IslandInput input)
{
    private static readonly Thickness ExpandedPadding = new(20, 16, 20, 18);

    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private static readonly Brush Secondary = Frozen(0xA0);
    internal static readonly Brush Track = Frozen(0x38);

    public FrameworkElement Compact(IslandContent? content, long receivedAt)
    {
        var row = Row();
        row.Height = theme.ClosedHeight;
        row.MinWidth = 84;
        row.HorizontalAlignment = HorizontalAlignment.Center;
        if (content is null)
            return Root(row, new Thickness(14, 0, 14, 0));
        if (Icon(content.Icon, 14) is { } icon)
        {
            icon.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(icon);
            row.MinWidth = 0;
        }
        var title = Text(content.Title, 13, Brushes.White, FontWeights.SemiBold);
        title.MinWidth = row.MinWidth;
        title.TextAlignment = TextAlignment.Center;
        row.Children.Add(title);
        if (content.Timeline is { Countdown: true } timeline)
        {
            row.MinWidth = title.MinWidth = 0;
            var left = Text("", 13, Brushes.White, FontWeights.SemiBold);
            left.Margin = new Thickness(8, 0, 0, 0);
            LiveTimeline.Attach(left, timeline, receivedAt, position => left.Text = timeline.Label(position));
            row.Children.Add(left);
        }
        return Root(row, new Thickness(14, 0, 14, 0));
    }

    public FrameworkElement Mini(IslandContent content, long receivedAt)
    {
        var grid = new Grid { Width = theme.ClosedHeight, Height = theme.ClosedHeight };
        var symbol = Icon(content.Icon, 11)
            ?? Text(content.Title.Length > 2 ? content.Title[..1] : content.Title, 12, Brushes.White, FontWeights.SemiBold);
        symbol.HorizontalAlignment = HorizontalAlignment.Center;
        grid.Children.Add(symbol);
        if (content.Timeline is { } timeline)
        {
            var ring = new Decorator();
            LiveTimeline.Attach(ring, timeline, receivedAt, position => ring.Child = Ring(timeline.FractionAt(position), Brushes.White));
            grid.Children.Add(Ring(1, Track));
            grid.Children.Add(ring);
        }
        else if (content.Progress is { } progress)
        {
            grid.Children.Add(Ring(1, Track));
            grid.Children.Add(Ring(progress, Brushes.White));
        }
        return Root(grid, default);
    }

    public FrameworkElement Notification(NotificationEntry entry) =>
        Root(Details(entry.Key, entry.Content, entry.ReceivedAt, interactive: false), new Thickness(18, 10, 20, 11));

    /// <param name="hidden">Pencereye sığmadığı için gösterilmeyen veya kırpılan içerikler.</param>
    public FrameworkElement Expanded(IslandSnapshot snapshot, out ContentKey[] hidden)
    {
        var stack = new StackPanel { Width = theme.ExpandedWidth };
        var keys = new List<ContentKey>();
        void Add(ContentKey key, IslandContent content, long receivedAt)
        {
            var details = Details(key, content, receivedAt, interactive: true);
            if (keys.Count > 0)
                details.Margin = new Thickness(0, 14, 0, 0);
            stack.Children.Add(details);
            keys.Add(key);
        }
        if (snapshot.Notification is { } n)
            Add(n.Key, n.Content, n.ReceivedAt);
        foreach (var entry in snapshot.Contents)
            Add(entry.Key, entry.Content, entry.ReceivedAt);

        var root = Root(stack, ExpandedPadding);
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double available = theme.WindowHeight - theme.TopMargin - ExpandedPadding.Top - ExpandedPadding.Bottom;
        var heights = stack.Children.Cast<UIElement>().Select(c => c.DesiredSize.Height).ToArray();
        int count = RowFit.Count(heights, available);
        stack.Children.RemoveRange(count, stack.Children.Count - count);
        root.InvalidateMeasure(); // Henüz ağaçta olmadığı için kendiliğinden yenilenmez.
        bool clipped = heights.Length > 0 && heights[0] > available;
        hidden = clipped ? [.. keys] : [.. keys.Skip(count)];
        return root;
    }

    private FrameworkElement Details(ContentKey key, IslandContent content, long receivedAt, bool interactive)
    {
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(Text(content.Title, 14, Brushes.White, FontWeights.SemiBold));
        if (content.Text is not null)
            lines.Children.Add(Text(content.Text, 12, Secondary, FontWeights.Normal));

        var top = new DockPanel();
        if (Icon(content.Icon, 20) is { } icon)
        {
            icon.Margin = new Thickness(0, 0, 14, 0);
            DockPanel.SetDock(icon, Dock.Left);
            top.Children.Add(icon);
        }
        top.Children.Add(lines);

        var stack = new StackPanel();
        stack.Children.Add(top);
        if (content.Timeline is { } timeline)
            stack.Children.Add(Timeline(key, timeline, receivedAt, interactive));
        else if (content.Progress is { } progress)
            stack.Children.Add(new DragBar("İlerleme") { Value = progress, Margin = new Thickness(0, 4, 0, 0) });
        if (interactive && content.Sliders is { } sliders)
            stack.Children.Add(Sliders(key, sliders));
        if (interactive && content.Actions is { } actions)
            stack.Children.Add(Buttons(actions, id => input.Action(key, id)));
        return stack;
    }

    private DockPanel Timeline(ContentKey key, IslandTimeline timeline, long receivedAt, bool interactive)
    {
        var bar = new DragBar("Süre", interactive && timeline.CanSeek ? input : null, new ControlRef(key))
        {
            Margin = new Thickness(8, 0, 8, 0),
        };
        var label = Text(IslandTimeline.Format(timeline.Duration), 11, Secondary, FontWeights.Normal);
        // En uzun yazıya göre yer ayrılır; rakam sayısı değişince çubuk kaymaz.
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        label.MinWidth = Math.Ceiling(label.DesiredSize.Width);
        var panel = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        panel.Children.Add(label);
        if (!timeline.Countdown)
        {
            var total = Text(IslandTimeline.Format(timeline.Duration), 11, Secondary, FontWeights.Normal);
            DockPanel.SetDock(total, Dock.Right);
            panel.Children.Add(total);
        }
        panel.Children.Add(bar);

        bar.Dragged += value => label.Text = timeline.Label(timeline.Duration * value);
        LiveTimeline.Attach(panel, timeline, receivedAt, position =>
        {
            if (bar.IsDragging)
                return;
            bar.Value = timeline.FractionAt(position);
            label.Text = timeline.Label(position);
        });
        return panel;
    }

    private StackPanel Sliders(ContentKey key, IReadOnlyList<IslandSlider> sliders)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var slider in sliders)
        {
            var label = Text(slider.Label, 12, Secondary, FontWeights.Normal);
            label.Width = 88;
            var row = new DockPanel { Height = 22 };
            row.Children.Add(label);
            row.Children.Add(new DragBar(slider.Label, input, new ControlRef(key, slider.Id)) { Value = slider.Value });
            stack.Children.Add(row);
        }
        return stack;
    }

    private WrapPanel Buttons(IReadOnlyList<IslandAction> actions, Action<string> onAction)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var action in actions)
        {
            var content = Row();
            var ink = action.Selected ? Brushes.Black : Brushes.White;
            if (Icon(action.Icon, 12, ink) is { } icon)
            {
                icon.Margin = new Thickness(0, 0, 6, 0);
                content.Children.Add(icon);
            }
            content.Children.Add(Text(action.Label, 12, ink, FontWeights.Normal));
            var button = new Button
            {
                Content = content,
                Style = (Style)Application.Current.FindResource("IslandButton"),
                Margin = new Thickness(0, 0, 8, 0),
            };
            // Butonun içeriği panel olduğu için adını kendisi çıkaramaz.
            AutomationProperties.SetName(button, action.Label);
            if (action.Selected)
            {
                button.Background = Brushes.White;
                AutomationProperties.SetItemStatus(button, "Seçili");
            }
            button.Click += (_, _) => onAction(action.Id);
            panel.Children.Add(button);
        }
        return panel;
    }

    private static Shape Ring(double progress, Brush brush)
    {
        const double thickness = 2, size = 26;
        const double radius = (size - thickness) / 2;
        if (progress >= 1)
            return new Ellipse { Width = size, Height = size, Stroke = brush, StrokeThickness = thickness };

        var (sin, cos) = Math.SinCos(2 * Math.PI * progress);
        const double center = size / 2;
        var figure = new PathFigure(new Point(center, center - radius),
            [new ArcSegment(new Point(center + radius * sin, center - radius * cos), new Size(radius, radius), 0,
                progress > 0.5, SweepDirection.Clockwise, true)], false);
        return new System.Windows.Shapes.Path
        {
            Width = size,
            Height = size,
            Data = new PathGeometry([figure]),
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
    }

    private FrameworkElement? Icon(IslandIcon? icon, double size, Brush? ink = null)
    {
        if (icon?.Glyph is { } glyph)
        {
            var text = Text(glyph, size, ink ?? Brushes.White, FontWeights.Normal);
            text.FontFamily = IconFont;
            return text;
        }
        if (icon?.Png is not { } png)
            return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(png);
            image.EndInit();
            image.Freeze();
            return new Image { Source = image, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        }
        catch (Exception e) // Bozuk PNG'de WIC çok farklı hata türleri üretir.
        {
            FileLog.Write("view", "İkon çözülemedi", e);
            return null;
        }
    }

    private static StackPanel Row() => new() { Orientation = Orientation.Horizontal };

    private TextBlock Text(string text, double size, Brush brush, FontWeight weight) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = brush,
        MaxWidth = theme.MaxTextWidth,
        TextTrimming = TextTrimming.CharacterEllipsis,
        // MaxWidth ile Stretch birlikte metni ortalar.
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static Border Root(FrameworkElement child, Thickness padding)
    {
        var root = new Border { Child = child, Padding = padding };
        System.Windows.Documents.TextElement.SetFontFamily(root, TextFont);
        return root;
    }

    private static SolidColorBrush Frozen(byte gray)
    {
        var brush = new SolidColorBrush(Color.FromRgb(gray, gray, gray));
        brush.Freeze();
        return brush;
    }
}
