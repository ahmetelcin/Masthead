using System.Windows;
using System.Windows.Controls;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island;

/// <summary>
/// Düğme sırası: adlılar satırı kenardan kenara doldurur, simgeler ilk satırın sağında kare durur.
/// Sığmayan düğmeler alttaki satırı yine tam doldurur; hiçbir satırın ucu boş kalmaz.
/// </summary>
public sealed class ButtonBar : StackPanel
{
    private const double Side = 26, Gap = 6, LabelPadding = 22, IconWidth = 18, FontSize = 12;

    private readonly List<ActionButton> _buttons = [];

    /// <param name="singleRow">Yer yoksa yeni satır açılmaz, uzun adlar kısalır.</param>
    public ButtonBar(ContentView view, IReadOnlyList<IslandAction> actions, double width, Action<string> onClick, bool singleRow = false)
    {
        foreach (var action in actions)
            _buttons.Add(new ActionButton(view, "IslandTileButton", !action.IconOnly, onClick) { Height = Side });

        double free = width - actions.Count(a => a.IconOnly) * (Side + Gap);
        var row = NewRow();
        for (int i = 0; i < actions.Count; i++)
        {
            var action = actions[i];
            if (action.IconOnly)
                continue;
            double wanted = view.Measure(action.Label, FontSize) + LabelPadding + (action.Icon is null ? 0 : IconWidth);
            if (!singleRow && row.Children.Count > 0 && wanted > free)
            {
                if (row == Children[0])
                    AddIcons(actions, row);
                row = NewRow();
                free = width;
            }
            free -= wanted + Gap;
            Add(row, _buttons[i], new GridLength(wanted, GridUnitType.Star));
        }
        if (row == Children[0])
            AddIcons(actions, row);
    }

    private Grid NewRow()
    {
        var row = new Grid { Margin = new Thickness(0, Children.Count > 0 ? Gap : 0, 0, 0) };
        Children.Add(row);
        return row;
    }

    private void AddIcons(IReadOnlyList<IslandAction> actions, Grid row)
    {
        for (int i = 0; i < actions.Count; i++)
        {
            if (actions[i].IconOnly)
                Add(row, _buttons[i], new GridLength(Side));
        }
    }

    private static void Add(Grid row, ActionButton button, GridLength width)
    {
        if (row.Children.Count > 0)
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
        Grid.SetColumn(button, row.ColumnDefinitions.Count);
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        row.Children.Add(button);
    }

    public void Set(IReadOnlyList<IslandAction> actions)
    {
        for (int i = 0; i < _buttons.Count; i++)
            _buttons[i].Set(actions[i]);
    }
}
