using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Kapalı adanın solunda duran simgeler; ör. çalışan bir programın maskotu.</summary>
public sealed class BadgeStrip : StackPanel
{
    private const double IconSize = 18, Edge = 8, Gap = 4;

    private readonly IReadOnlyList<ContentKey> _keys;

    public BadgeStrip(ContentView view, IReadOnlyList<IslandBadge> badges)
    {
        _keys = [.. badges.Select(b => b.Key)];
        Orientation = Orientation.Horizontal;
        Margin = new Thickness(badges.Count > 0 ? Edge : 0, 0, 0, 0);
        foreach (var _ in badges)
            Children.Add(new IconBox(view, IconSize) { Margin = new Thickness(0, 0, Gap, 0), VerticalAlignment = VerticalAlignment.Center });
        TrySet(badges);
    }

    /// <summary>Hapın içeriğinin soluna koyar.</summary>
    public FrameworkElement Beside(FrameworkElement content) =>
        _keys.Count == 0 ? content : ContentView.Root(new StackPanel { Orientation = Orientation.Horizontal, Children = { this, content } }, default);

    /// <returns>Simgelerin sahipleri değiştiyse <c>false</c>: yeniden kurulmalı.</returns>
    public bool TrySet(IReadOnlyList<IslandBadge> badges)
    {
        if (!badges.Select(b => b.Key).SequenceEqual(_keys))
            return false;
        for (int i = 0; i < badges.Count; i++)
            ((IconBox)Children[i]).Set(badges[i].Icon, Brushes.White);
        return true;
    }

    /// <param name="x">Hapın sol ucundan uzaklık.</param>
    public ContentKey? KeyAt(double x) => x < 0 || x >= Edge + _keys.Count * (IconSize + Gap) ? null
        : _keys[Math.Clamp((int)((x - Edge) / (IconSize + Gap)), 0, _keys.Count - 1)];
}
