using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Media;

namespace DynamicBaba.App.Island;

/// <summary>Önceki, şimdiki ve sonraki satır. Hem ikinci menüde hem kapalı adanın söz hapında kullanılır.</summary>
public static class LyricsView
{
    /// <summary>Sözsüz bölümler nota ile gösterilir.</summary>
    private const string Music = "♪";

    public static FrameworkElement Panel(ContentView view, Lyrics lyrics, int index, Size size)
    {
        double width = size.Width - 32;
        var current = Line(view, TextAt(lyrics, index), 14.5, Brushes.White, FontWeights.SemiBold, width);
        current.TextWrapping = TextWrapping.Wrap;
        current.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        current.LineHeight = 19;
        current.MaxHeight = 39;
        current.Margin = new Thickness(0, 3, 0, 3);
        var stack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                Line(view, index > 0 ? TextAt(lyrics, index - 1) : "", 11.5, ContentView.Secondary, FontWeights.Normal, width),
                current,
                Line(view, index + 1 < lyrics.Lines.Count ? TextAt(lyrics, index + 1) : "", 11.5, ContentView.Secondary, FontWeights.Normal, width),
            },
        };
        var root = ContentView.Root(stack, new Thickness(16, 0, 16, 0));
        (root.Width, root.Height) = (size.Width, size.Height);
        return root;
    }

    public static FrameworkElement Pill(ContentView view, Lyrics lyrics, int index, double maxWidth, double height)
    {
        var root = ContentView.Root(Line(view, TextAt(lyrics, index), 12.5, Brushes.White, FontWeights.SemiBold, maxWidth), new Thickness(14, 0, 14, 0));
        root.Height = height;
        return root;
    }

    internal static string TextAt(Lyrics lyrics, int index) =>
        index >= 0 && lyrics.Lines[index].Text is { Length: > 0 } text ? text : Music;

    private static TextBlock Line(ContentView view, string text, double size, Brush ink, FontWeight weight, double maxWidth)
    {
        var line = view.Text(size, ink, weight, text);
        line.MaxWidth = maxWidth;
        line.HorizontalAlignment = HorizontalAlignment.Center;
        line.TextAlignment = TextAlignment.Center;
        return line;
    }
}
