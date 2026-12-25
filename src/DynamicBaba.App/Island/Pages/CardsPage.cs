using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Satırları iki sütunlu kutularda gösterir. Dörtten fazlaysa kutular tek satıra iner.</summary>
public sealed class CardsPage : Page
{
    private readonly Head _head;
    private readonly List<ActionButton> _actions = [];
    private readonly List<(TextBlock Label, TextBlock Text)> _cards = [];

    public CardsPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var _ in (entry.Content.Actions ?? []).Take(2))
        {
            var button = new ActionButton(view, "IslandButton", showLabel: true, id => input.Action(Key, id)) { Margin = new Thickness(6, 0, 0, 0) };
            _actions.Add(button);
            buttons.Children.Add(button);
        }
        Top(_head = new Head(view, buttons), 10);

        int count = entry.Content.Rows!.Count;
        bool roomy = count <= 4;
        var tiles = Tiles(count, count == 1 ? 1 : 2);
        // Tek satırlık birkaç kutu bütün sayfaya yayılıp dev görünmesin.
        tiles.MaxHeight = tiles.Rows * (roomy ? 64 : 38) + 6;
        tiles.VerticalAlignment = VerticalAlignment.Top;
        for (int i = 0; i < count; i++)
        {
            var label = view.Text(12, ContentView.Secondary, FontWeights.Normal);
            var text = view.Text(roomy ? 17 : 12.5, Brushes.White, FontWeights.SemiBold);
            Panel content;
            if (roomy)
            {
                content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { label, text } };
            }
            else
            {
                DockPanel.SetDock(text, Dock.Right);
                text.Margin = new Thickness(6, 0, 0, 0);
                content = new DockPanel { Children = { text, label } };
            }
            content.Margin = new Thickness(13, 0, 11, 0);
            var tile = Tile(content);
            tile.MinHeight = roomy ? 56 : 26;
            tiles.Children.Add(tile);
            _cards.Add((label, text));
        }
        Body.Children.Add(tiles);
    }

    protected override void Write(ContentEntry entry)
    {
        var c = entry.Content;
        _head.Set(c);
        for (int i = 0; i < _actions.Count; i++)
            _actions[i].Set(c.Actions![i]);
        for (int i = 0; i < _cards.Count; i++)
        {
            ContentView.SetText(_cards[i].Label, c.Rows![i].Label);
            ContentView.SetText(_cards[i].Text, c.Rows[i].Text);
        }
    }
}
