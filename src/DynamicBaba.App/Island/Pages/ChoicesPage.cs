using System.Windows;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Birini seçmek için büyük kutular; ör. EQ ayarları.</summary>
public sealed class ChoicesPage : Page
{
    private readonly Head _head;
    private readonly List<ActionButton> _choices = [];

    public ChoicesPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        Top(_head = new Head(view), 10);
        int count = entry.Content.Actions!.Count;
        var tiles = Tiles(count, count is 1 or 2 or 4 ? 2 : 3);
        tiles.MaxHeight = tiles.Rows * 62 + 6;
        tiles.VerticalAlignment = VerticalAlignment.Stretch;
        foreach (var _ in entry.Content.Actions)
        {
            var button = new ActionButton(view, "IslandTileButton", showLabel: true, id => input.Action(Key, id)) { Margin = new Thickness(3) };
            _choices.Add(button);
            tiles.Children.Add(button);
        }
        Body.Children.Add(tiles);
    }

    protected override void Write(ContentEntry entry)
    {
        _head.Set(entry.Content);
        for (int i = 0; i < _choices.Count; i++)
            _choices[i].Set(entry.Content.Actions![i]);
    }
}
