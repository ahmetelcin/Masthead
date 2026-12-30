using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Kapalı adanın solundaki balonda duran simgeler; ör. çalışan bir programın maskotu. Tek simgede balon yuvarlaktır.</summary>
public sealed class BadgeStrip : StackPanel
{
    private const double IconSize = 22, Gap = 4;

    private readonly IReadOnlyList<ContentKey> _keys;
    private readonly double _edge;

    /// <param name="height">Balonun yüksekliği.</param>
    public BadgeStrip(ContentView view, IReadOnlyList<IslandBadge> badges, double height)
    {
        _keys = [.. badges.Select(b => b.Key)];
        _edge = (height - IconSize) / 2;
        Orientation = Orientation.Horizontal;
        Height = height;
        Width = 2 * _edge + badges.Count * (IconSize + Gap) - Gap;
        foreach (var _ in badges)
            Children.Add(new IconBox(view, IconSize) { Margin = new Thickness(Children.Count == 0 ? _edge : Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        TrySet(badges);
    }

    /// <returns>Simgelerin sahipleri değiştiyse <c>false</c>: yeniden kurulmalı.</returns>
    public bool TrySet(IReadOnlyList<IslandBadge> badges)
    {
        if (!badges.Select(b => b.Key).SequenceEqual(_keys))
            return false;
        for (int i = 0; i < badges.Count; i++)
            ((IconBox)Children[i]).Set(badges[i].Icon, Brushes.White);
        return true;
    }

    /// <param name="x">Balonun sol ucundan uzaklık.</param>
    public ContentKey? KeyAt(double x) => _keys.Count == 0 ? null : _keys[Math.Clamp((int)((x - _edge) / (IconSize + Gap)), 0, _keys.Count - 1)];
}
