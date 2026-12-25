using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using DynamicBaba.App.Logging;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island;

/// <summary>Ortak içerik modelini adanın şablonlarıyla çizer.</summary>
public static class ContentView
{
    public const double ClosedHeight = 32;
    private const double MaxTextWidth = 260;
    private const double ExpandedWidth = 340;

    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private static readonly Brush Secondary = Frozen(0xA0);
    private static readonly Brush Track = Frozen(0x38);

    public static FrameworkElement Compact(IslandContent? content)
    {
        var row = Row();
        row.Height = ClosedHeight;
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
        return Root(row, new Thickness(14, 0, 14, 0));
    }

    public static FrameworkElement Mini(IslandContent content)
    {
        var grid = new Grid { Width = ClosedHeight, Height = ClosedHeight };
        var symbol = Icon(content.Icon, 11)
            ?? Text(content.Title.Length > 2 ? content.Title[..1] : content.Title, 12, Brushes.White, FontWeights.SemiBold);
        symbol.HorizontalAlignment = HorizontalAlignment.Center;
        grid.Children.Add(symbol);
        if (content.Progress is { } progress)
        {
            grid.Children.Add(Ring(1, Track));
            grid.Children.Add(Ring(progress, Brushes.White));
        }
        return Root(grid, default);
    }

    public static FrameworkElement Notification(IslandContent content) =>
        Root(Details(content, null), new Thickness(18, 10, 20, 11));

    public static FrameworkElement Expanded(IslandSnapshot snapshot, Action<ContentKey, string> onAction)
    {
        var stack = new StackPanel { Width = ExpandedWidth };
        IEnumerable<(ContentKey Key, IslandContent Content)> rows = snapshot.Contents.Select(c => (c.Key, c.Content));
        if (snapshot.Notification is { } n)
            rows = rows.Prepend((n.Key, n.Content));
        // Üç satır, pencerenin sabit yüksekliğine sığan en fazla içerik.
        foreach (var (key, content) in rows.Take(3))
        {
            var details = Details(content, id => onAction(key, id));
            if (stack.Children.Count > 0)
                details.Margin = new Thickness(0, 14, 0, 0);
            stack.Children.Add(details);
        }
        return Root(stack, new Thickness(20, 16, 20, 18));
    }

    private static FrameworkElement Details(IslandContent content, Action<string>? onAction)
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
        if (content.Progress is { } progress)
            stack.Children.Add(Bar(progress));
        if (onAction is not null && content.Actions is { } actions)
            stack.Children.Add(Buttons(actions, onAction));
        return stack;
    }

    private static WrapPanel Buttons(IReadOnlyList<IslandAction> actions, Action<string> onAction)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var action in actions)
        {
            var content = Row();
            if (Icon(action.Icon, 12) is { } icon)
            {
                icon.Margin = new Thickness(0, 0, 6, 0);
                content.Children.Add(icon);
            }
            content.Children.Add(Text(action.Label, 12, Brushes.White, FontWeights.Normal));
            var button = new Button
            {
                Content = content,
                Style = (Style)Application.Current.FindResource("IslandButton"),
                Margin = new Thickness(0, 0, 8, 0),
            };
            button.Click += (_, _) => onAction(action.Id);
            panel.Children.Add(button);
        }
        return panel;
    }

    private static Grid Bar(double progress)
    {
        var bar = new Grid { Height = 4, Margin = new Thickness(0, 10, 0, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(progress, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - progress, GridUnitType.Star) });
        var track = new Border { Background = Track, CornerRadius = new CornerRadius(2) };
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track);
        bar.Children.Add(new Border { Background = Brushes.White, CornerRadius = new CornerRadius(2) });
        return bar;
    }

    private static Shape Ring(double progress, Brush brush)
    {
        const double thickness = 2, size = 26;
        const double radius = (size - thickness) / 2;
        if (progress >= 1)
            return new Ellipse { Width = size, Height = size, Stroke = brush, StrokeThickness = thickness };

        var (sin, cos) = Math.SinCos(2 * Math.PI * progress);
        const double center = ClosedHeight / 2;
        var figure = new PathFigure(new Point(center, center - radius),
            [new ArcSegment(new Point(center + radius * sin, center - radius * cos), new Size(radius, radius), 0,
                progress > 0.5, SweepDirection.Clockwise, true)], false);
        return new System.Windows.Shapes.Path
        {
            Data = new PathGeometry([figure]),
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
    }

    private static FrameworkElement? Icon(IslandIcon? icon, double size)
    {
        if (icon?.Glyph is { } glyph)
        {
            var text = Text(glyph, size, Brushes.White, FontWeights.Normal);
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

    private static TextBlock Text(string text, double size, Brush brush, FontWeight weight) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = brush,
        MaxWidth = MaxTextWidth,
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
