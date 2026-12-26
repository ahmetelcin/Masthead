using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.App.Island.Pages;

/// <summary>Büyük menüde satırlar: her biri büyük değerli bir kart, yan yana iki tane.</summary>
public sealed class CardsPage : Page
{
    private const double Gap = 8;

    private readonly Head _head;
    private readonly List<ActionButton> _actions = [];
    private readonly List<(IconBox Icon, TextBlock Label, TextBlock Note, TextBlock Text, DragBar? Bar)> _cards = [];

    public CardsPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        var rows = entry.Content.Rows!;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var _ in entry.Content.Actions ?? [])
        {
            var button = new ActionButton(view, "IslandButton", showLabel: true, id => input.Action(Key, id)) { Margin = new Thickness(6, 0, 0, 0) };
            _actions.Add(button);
            buttons.Children.Add(button);
        }
        Top(_head = new Head(view, buttons), 8);

        double width = view.Theme.PageWidth, half = (width - Gap) / 2;
        bool bars = rows.Any(r => r.Value is not null);
        // Sağ ve alt boşluklar kartlara aittir; kenardakiler taşmasın diye geri alınır.
        var panel = new WrapPanel { Margin = new Thickness(0, 0, -Gap, -Gap) };
        for (int i = 0; i < rows.Count; i++)
        {
            bool wide = rows.Count % 2 == 1 && i == 0;
            panel.Children.Add(new Border
            {
                Child = Card(view, wide ? width : half, rows[i].Value is not null),
                Width = wide ? width : half,
                Height = bars ? 70 : 54,
                Background = ContentView.Tile,
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(13, 0, 13, 0),
                Margin = new Thickness(0, 0, Gap, Gap),
            });
        }
        Body.Children.Add(panel);
    }

    private StackPanel Card(ContentView view, double width, bool hasBar)
    {
        var icon = new IconBox(view, 18) { Margin = new Thickness(0, 0, 11, 0) };
        var text = view.Text(18, Brushes.White, FontWeights.SemiBold);
        text.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(text, Dock.Right);
        var label = view.Text(13, Brushes.White, FontWeights.SemiBold);
        var note = view.Text(11.5, ContentView.Secondary, FontWeights.Normal);
        label.MaxWidth = note.MaxWidth = width - 2 * 13 - 29;
        var line = new DockPanel
        {
            Children = { icon, text, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { label, note } } },
        };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { line } };
        DragBar? bar = null;
        if (hasBar)
            stack.Children.Add(bar = new DragBar(Texts.Get("name.level")) { Ink = view.Accent, Thickness = 4, Height = 8, Margin = new Thickness(0, 6, 0, 0) });
        _cards.Add((icon, label, note, text, bar));
        return stack;
    }

    protected override void Write(ContentEntry entry)
    {
        var c = entry.Content;
        _head.Set(c);
        for (int i = 0; i < _actions.Count; i++)
            _actions[i].Set(c.Actions![i]);
        for (int i = 0; i < _cards.Count; i++)
        {
            var row = c.Rows![i];
            var (icon, label, note, text, bar) = _cards[i];
            icon.Set(row.Icon, ContentView.Secondary);
            ContentView.SetText(label, row.Label);
            ContentView.SetText(note, row.Note ?? "");
            note.Visibility = row.Note is null ? Visibility.Collapsed : Visibility.Visible;
            ContentView.SetText(text, row.Text);
            if (bar is not null)
                bar.Value = row.Value ?? 0;
        }
    }
}
