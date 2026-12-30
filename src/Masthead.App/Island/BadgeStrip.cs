using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Kapalı adanın solundaki balonda duran simgeler; ör. Claude'un maskotu veya inen oyun. Tek simgede balon yuvarlaktır.</summary>
public sealed class BadgeStrip : StackPanel
{
    // Yer, simgenin çevresindeki halka kadardır.
    private const double Place = 26, Gap = 2, Picture = 22, Glyph = 14, Ringed = 13;

    private readonly ContentView _view;
    private readonly IReadOnlyList<ContentKey> _keys;
    private readonly IslandBadge?[] _shown;
    private readonly double _edge;

    /// <param name="height">Balonun yüksekliği.</param>
    public BadgeStrip(ContentView view, IReadOnlyList<IslandBadge> badges, double height)
    {
        _view = view;
        _keys = [.. badges.Select(b => b.Key)];
        _shown = new IslandBadge?[badges.Count];
        _edge = (height - Place) / 2;
        Orientation = Orientation.Horizontal;
        Height = height;
        Width = 2 * _edge + badges.Count * (Place + Gap) - Gap;
        foreach (var _ in badges)
            Children.Add(new Decorator { Width = Place, Height = Place, Margin = new Thickness(Children.Count == 0 ? _edge : Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        TrySet(badges);
    }

    /// <returns>Simgelerin sahipleri değiştiyse <c>false</c>: yeniden kurulmalı.</returns>
    public bool TrySet(IReadOnlyList<IslandBadge> badges)
    {
        if (!badges.Select(b => b.Key).SequenceEqual(_keys))
            return false;
        for (int i = 0; i < badges.Count; i++)
        {
            if (_shown[i] == badges[i])
                continue;
            _shown[i] = badges[i];
            ((Decorator)Children[i]).Child = Create(badges[i]);
        }
        return true;
    }

    private Grid Create(IslandBadge badge)
    {
        double size = badge.Progress is not null ? Ringed : badge.Icon.Png is null ? Glyph : Picture;
        var icon = new IconBox(_view, size) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        icon.Set(badge.Icon, Brushes.White);
        var grid = new Grid { Children = { icon } };
        if (badge.Progress is { } progress)
            grid.Children.Add(_view.Ring(progress));
        return grid;
    }

    /// <param name="x">Balonun sol ucundan uzaklık.</param>
    public ContentKey? KeyAt(double x) => _keys.Count == 0 ? null : _keys[Math.Clamp((int)((x - _edge) / (Place + Gap)), 0, _keys.Count - 1)];
}
