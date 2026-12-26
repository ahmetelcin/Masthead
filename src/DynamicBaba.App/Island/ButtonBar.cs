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

    /// <param name="maxRows">Bundan çok satır gerekirse düğmeler ikişer dizilir, uzun adlar kısalır.</param>
    /// <param name="singleRow">Yer yoksa yeni satır açılmaz, uzun adlar kısalır.</param>
    public ButtonBar(ContentView view, IReadOnlyList<IslandAction> actions, double width, Action<string> onClick, bool singleRow = false, int maxRows = 3)
    {
        // Eylemlerle aynı sırada tutulur; Set onları sırayla yazar.
        foreach (var action in actions)
            _buttons.Add(new ActionButton(view, "IslandTileButton", !action.IconOnly, onClick) { Height = Side });

        var icons = Enumerable.Range(0, actions.Count).Where(i => actions[i].IconOnly).ToArray();
        (int Index, double Width)[] named = [.. Enumerable.Range(0, actions.Count).Except(icons).Select(i =>
            (i, view.Measure(actions[i].Label, FontSize) + LabelPadding + (actions[i].Icon is null ? 0 : IconWidth)))];
        double first = width - icons.Length * (Side + Gap);
        var rows = singleRow ? [named] : Split(named, first, width, maxRows);
        for (int r = 0; r < Math.Max(1, rows.Count); r++)
        {
            var row = new Grid { Margin = new Thickness(0, r > 0 ? Gap : 0, 0, 0) };
            foreach (var (index, wanted) in r < rows.Count ? rows[r] : [])
                Add(row, _buttons[index], new GridLength(wanted, GridUnitType.Star));
            foreach (int index in r == 0 ? icons : [])
                Add(row, _buttons[index], new GridLength(Side));
            Children.Add(row);
        }
    }

    /// <summary>Sığdığı kadarını yan yana koyar; bu çok satır tutarsa ilk satırdan sonrasını ikişer dizer.</summary>
    private static List<(int Index, double Width)[]> Split((int Index, double Width)[] buttons, double first, double width, int maxRows)
    {
        var rows = new List<(int, double)[]>();
        for (int start = 0; start < buttons.Length;)
        {
            double free = rows.Count == 0 ? first : width;
            int count = 0;
            while (start + count < buttons.Length && (count == 0 || buttons[start + count].Width <= free))
                free -= buttons[start + count++].Width + Gap;
            rows.Add(buttons[start..(start + count)]);
            start += count;
        }
        return rows.Count <= maxRows ? rows : [rows[0], .. buttons[rows[0].Length..].Chunk(2)];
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
