using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Masthead.App.Logging;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Hapların görünümü ve içerik görünümlerinin ortak parçaları.</summary>
/// <param name="parent">Renk ve çözülmüş resimler bununla paylaşılır.</param>
public sealed class ContentView(IslandTheme theme, ContentView? parent = null)
{
    private sealed record Decoded(BitmapSource? Image, CoverColor? Color);

    /// <summary>Aynı resim hem haplarda hem sayfada görünür; bayt dizisi bırakılınca kaydı da gider.</summary>
    private readonly ConditionalWeakTable<byte[], Decoded> _images = parent?._images ?? [];

    private Color _accent = Colors.White;

    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    internal static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    internal static readonly Brush Secondary = Frozen(0xFF, 0x99);
    internal static readonly Brush Track = Frozen(0xFF, 0x2A);
    /// <summary>Kutu ve kartların zemini. Yarı saydam: altındaki renge uyar.</summary>
    internal static readonly Brush Tile = Frozen(0xFF, 0x17);
    internal static readonly Brush TileFill = Frozen(0xFF, 0x44);

    public FrameworkElement Compact(IslandContent? content, long receivedAt)
    {
        var row = Row();
        row.Height = theme.ClosedHeight;
        row.MinWidth = 84;
        row.HorizontalAlignment = HorizontalAlignment.Center;
        if (content is null)
            return Root(row, new Thickness(16, 0, 16, 0));
        if (content.Icon is not null)
        {
            var icon = new IconBox(this, 13) { Margin = new Thickness(0, 0, 8, 0) };
            icon.Set(content.Icon, Secondary);
            row.Children.Add(icon);
            row.MinWidth = 0;
        }
        var title = Text(12.5, Brushes.White, FontWeights.SemiBold);
        title.Text = content.Title;
        title.MinWidth = row.MinWidth;
        title.TextAlignment = TextAlignment.Center;
        row.Children.Add(title);
        if (content.Timeline is { } timeline && (timeline.Countdown || timeline.Endless))
        {
            row.MinWidth = title.MinWidth = 0;
            // Simgesi olan sayacın adı yazılmaz; duraklatılınca rakamlar soluklaşır.
            bool named = content.Icon is null;
            title.Visibility = named ? Visibility.Visible : Visibility.Collapsed;
            var left = Text(12.5, timeline.Rate > 0 ? Brushes.White : Secondary, FontWeights.SemiBold);
            left.Margin = new Thickness(named ? 8 : 0, 0, 0, 0);
            _ = new LiveTimeline(left, timeline, receivedAt, (t, position) => SetText(left, t.Label(position)));
            row.Children.Add(left);
        }
        else if (content.Progress is { } progress)
        {
            row.MinWidth = title.MinWidth = 0;
            var percent = Text(12.5, Secondary, FontWeights.SemiBold, Phrases.Percent((int)Math.Round(progress * 100)));
            percent.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(percent);
        }
        return Root(row, new Thickness(16, 0, 16, 0));
    }

    public FrameworkElement Mini(IslandContent content, long receivedAt)
    {
        var grid = new Grid { Width = theme.ClosedHeight, Height = theme.ClosedHeight };
        FrameworkElement symbol;
        if (content.Icon is not null)
        {
            var icon = new IconBox(this, 13);
            icon.Set(content.Icon, Brushes.White);
            symbol = icon;
        }
        else
        {
            symbol = Text(12, Brushes.White, FontWeights.SemiBold, content.Title.Length > 2 ? System.Globalization.StringInfo.GetNextTextElement(content.Title) : content.Title);
        }
        symbol.HorizontalAlignment = HorizontalAlignment.Center;
        grid.Children.Add(symbol);
        if (content.Timeline is { } timeline)
        {
            var ring = new Decorator();
            _ = new LiveTimeline(ring, timeline, receivedAt, (t, position) => ring.Child = Ring(t.FractionAt(position), Accent));
            grid.Children.Add(Ring(1, Track));
            grid.Children.Add(ring);
        }
        else if (content.Progress is { } progress)
        {
            grid.Children.Add(Ring(progress));
        }
        return Root(grid, default);
    }

    internal Grid Ring(double progress) => new() { Children = { Ring(1, Track), Ring(progress, Accent) } };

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

    internal TextBlock Glyph(string glyph, double size, Brush ink)
    {
        var text = Text(size, ink, FontWeights.Normal, glyph);
        text.FontFamily = IconFont;
        text.HorizontalAlignment = HorizontalAlignment.Center;
        return text;
    }

    internal BitmapSource? Image(byte[]? png) => png is null ? null : _images.GetValue(png, Decode).Image;

    private static Decoded Decode(byte[] png)
    {
        BitmapSource? decoded = null;
        CoverColor? color = null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(png);
            image.EndInit();
            image.Freeze();
            var pixels = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            var bytes = new byte[pixels.PixelWidth * pixels.PixelHeight * 4];
            pixels.CopyPixels(bytes, pixels.PixelWidth * 4, 0);
            decoded = image;
            color = CoverColor.From(bytes);
        }
        catch (Exception e) // Bozuk PNG'de WIC çok farklı hata türleri üretir.
        {
            FileLog.Write("view", "Couldn't decode the icon", e);
        }
        return new Decoded(decoded, color);
    }

    /// <returns>Resmin baskın rengi; simgelerde ve renksiz kapaklarda <c>null</c>.</returns>
    internal CoverColor? ColorOf(IslandIcon? icon) => icon?.Png is { } png ? _images.GetValue(png, Decode).Color : null;

    /// <summary>
    /// Çubukların, noktaların ve seçili düğmelerin rengi: şarkı varken kapağın rengi, yoksa temanınki.
    /// Fırça paylaşılır; rengi değişince onu kullanan her şey kendiliğinden yenilenir.
    /// </summary>
    internal SolidColorBrush Accent { get; } = parent?.Accent ?? new(Colors.White);

    internal void SetTheme(CoverColor? color)
    {
        var next = Looks.Current.Tint(color).Accent.ToColor();
        if (next == _accent)
            return;
        _accent = next;
        Accent.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(next, TimeSpan.FromMilliseconds(300)).Paced());
    }

    internal IslandTheme Theme => theme;

    /// <summary>Aynı sayfaları başka genişlikte çizmek için.</summary>
    internal ContentView Resized(IslandTheme size) => new(size, parent ?? this);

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
        var root = new Border { Child = child, Padding = padding, UseLayoutRounding = true };
        System.Windows.Documents.TextElement.SetFontFamily(root, TextFont);
        return root;
    }

    private static SolidColorBrush Frozen(byte gray, byte alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, gray, gray, gray));
        brush.Freeze();
        return brush;
    }
}
