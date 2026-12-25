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

/// <summary>Hapların görünümü ve içerik görünümlerinin ortak parçaları.</summary>
public sealed class ContentView(IslandTheme theme)
{

    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    internal static readonly Brush Secondary = Frozen(0xA0);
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
        var title = Text(13, Brushes.White, FontWeights.SemiBold);
        title.Text = content.Title;
        title.MinWidth = row.MinWidth;
        title.TextAlignment = TextAlignment.Center;
        row.Children.Add(title);
        if (content.Timeline is { Countdown: true } timeline)
        {
            row.MinWidth = title.MinWidth = 0;
            var left = Text(13, Brushes.White, FontWeights.SemiBold);
            left.Margin = new Thickness(8, 0, 0, 0);
            _ = new LiveTimeline(left, timeline, receivedAt, (t, position) => SetText(left, t.Label(position)));
            row.Children.Add(left);
        }
        return Root(row, new Thickness(14, 0, 14, 0));
    }

    public FrameworkElement Mini(IslandContent content, long receivedAt)
    {
        var grid = new Grid { Width = theme.ClosedHeight, Height = theme.ClosedHeight };
        var symbol = Icon(content.Icon, 11)
            ?? Text(12, Brushes.White, FontWeights.SemiBold, content.Title.Length > 2 ? content.Title[..1] : content.Title);
        symbol.HorizontalAlignment = HorizontalAlignment.Center;
        grid.Children.Add(symbol);
        if (content.Timeline is { } timeline)
        {
            var ring = new Decorator();
            _ = new LiveTimeline(ring, timeline, receivedAt, (t, position) => ring.Child = Ring(t.FractionAt(position), Brushes.White));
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
        Root(new ContentRow(new ContentEntry(entry.Key, entry.Content, entry.ReceivedAt), this, null), new Thickness(18, 10, 20, 11));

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

    internal FrameworkElement? Icon(IslandIcon? icon, double size, Brush? ink = null)
    {
        if (icon?.Glyph is { } glyph)
        {
            var text = Text(size, ink ?? Brushes.White, FontWeights.Normal, glyph);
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

    internal IslandTheme Theme => theme;

    /// <summary>Aynı yazıyı yeniden atamak yerleşimi boşuna tetikler.</summary>
    internal static void SetText(TextBlock block, string text)
    {
        if (block.Text != text)
            block.Text = text;
    }

    internal double Measure(string text, double size)
    {
        var block = Text(size, Brushes.White, FontWeights.Normal, text);
        block.FontFamily = TextFont;
        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return block.DesiredSize.Width;
    }

    /// <summary>Kapalı hapta aynı görünecek içerik için hap yeniden kurulmaz.</summary>
    internal static bool LooksSame(ContentEntry? a, ContentEntry? b) => a is null || b is null
        ? a is null && b is null
        : a.Key == b.Key && a.Content.Title == b.Content.Title && a.Content.Progress == b.Content.Progress
            && a.Content.Icon?.Glyph == b.Content.Icon?.Glyph && ReferenceEquals(a.Content.Icon?.Png, b.Content.Icon?.Png)
            && a.Content.Timeline == b.Content.Timeline && (a.Content.Timeline is null || a.ReceivedAt == b.ReceivedAt);

    private static StackPanel Row() => new() { Orientation = Orientation.Horizontal };

    internal TextBlock Text(double size, Brush brush, FontWeight weight, string text = "") => new()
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

    internal static Border Root(FrameworkElement child, Thickness padding)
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
