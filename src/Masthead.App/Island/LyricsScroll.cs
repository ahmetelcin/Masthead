using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Media;

namespace Masthead.App.Island;

/// <summary>Bütün sözler alt alta; söylenen satır ortada kalacak biçimde kayar.</summary>
public sealed class LyricsScroll : Border
{
    private const double Side = 16;
    private static readonly Duration Slide = TimeSpan.FromMilliseconds(350);

    private readonly ContentView _view;
    private readonly LyricClock _clock;
    private readonly double _lineWidth;
    private readonly TranslateTransform _offset = new();
    private readonly List<TextBlock> _lines = [];
    /// <summary>Her satırın ortasının sözlerin başına uzaklığı.</summary>
    private double[] _centers = [];
    private Lyrics? _lyrics;
    private int _index;

    public LyricsScroll(ContentView view, double width, double height)
    {
        _view = view;
        _lineWidth = width - 2 * Side;
        (Width, Height) = (width, height);
        CornerRadius = new CornerRadius(16);
        Background = ContentView.Tile;
        AutomationProperties.SetName(this, Texts.Get("name.lyrics"));
        _clock = new LyricClock(Show);
    }

    /// <param name="entry">Sözü ve süresi olan içerik; <c>null</c> saati durdurur.</param>
    public void Set(ContentEntry? entry)
    {
        if (entry?.Content.Lyrics is { } lyrics && lyrics != _lyrics)
            Build(lyrics);
        _clock.Set(entry);
    }

    private void Build(Lyrics lyrics)
    {
        _lyrics = lyrics;
        _index = int.MinValue;
        _lines.Clear();
        var stack = new StackPanel { Width = _lineWidth };
        for (int i = 0; i < lyrics.Lines.Count; i++)
        {
            // Kalınlık hep aynı: satır sırası gelince başka yerden bölünmez.
            var line = _view.Text(14, ContentView.Secondary, FontWeights.SemiBold, LyricsView.TextAt(lyrics, i));
            line.MaxWidth = _lineWidth;
            line.TextWrapping = TextWrapping.Wrap;
            line.TextAlignment = TextAlignment.Center;
            line.HorizontalAlignment = HorizontalAlignment.Center;
            line.Margin = new Thickness(0, 4, 0, 4);
            _lines.Add(line);
            stack.Children.Add(line);
        }
        var root = ContentView.Root(stack, default);
        root.RenderTransform = _offset;
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double top = 0;
        _centers = [.. _lines.Select(l => (top += l.DesiredSize.Height) - l.DesiredSize.Height / 2)];
        Canvas.SetLeft(root, Side);
        Child = new Canvas
        {
            ClipToBounds = true,
            Children = { root },
            OpacityMask = new LinearGradientBrush(
                [new(Colors.Transparent, 0), new(Colors.Black, 0.25), new(Colors.Black, 0.75), new(Colors.Transparent, 1)],
                // Oran değil DIP: oran, görünmeyen satırlar dahil bütün sözlere göre hesaplanır.
                new Point(0, 0), new Point(0, Height)) { MappingMode = BrushMappingMode.Absolute },
        };
    }

    private void Show(int index)
    {
        if (index == _index || _lines.Count == 0)
            return;
        bool first = _index == int.MinValue;
        if (_index >= 0)
            _lines[_index].Foreground = ContentView.Secondary;
        if (index >= 0)
            _lines[index].Foreground = Brushes.White;
        _index = index;
        double to = Height / 2 - _centers[Math.Max(0, index)];
        _offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(to, first ? TimeSpan.Zero : Motion.Slide(Slide))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }.Paced());
    }
}
