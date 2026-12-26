using System.Windows;
using System.Windows.Controls;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Birini seçmek için küçük kutular; ör. EQ ayarları.</summary>
public sealed class ChoicesPage : Page
{
    private readonly Head _head;
    private readonly List<ActionButton> _choices = [];

    public ChoicesPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        Top(_head = new Head(view), 6);
        int count = entry.Content.Actions!.Count;
        var tiles = new System.Windows.Controls.Primitives.UniformGrid
        {
            Columns = count is 1 or 2 or 4 ? 2 : 3,
            Margin = new Thickness(-3),
            VerticalAlignment = VerticalAlignment.Top,
        };
        foreach (var _ in entry.Content.Actions)
        {
            var button = new ActionButton(view, "IslandTileButton", showLabel: true, id => input.Action(Key, id)) { Margin = new Thickness(3), Height = view.Theme.Wide ? 36 : 27 };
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
