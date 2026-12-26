using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Satır satır liste: simge, ad, soluk açıklama, ince çubuk ve değer. Kalabalıksa iki sütuna geçer.</summary>
public sealed class ListPage : Page
{
    private const int MaxSingle = 4;
    private const double MinBarWidth = 260;

    private readonly Head? _head;
    private readonly List<ActionButton> _actions = [];
    private readonly List<(IconBox Icon, TextBlock Label, TextBlock Note, DragBar? Bar, TextBlock Text)> _rows = [];

    public ListPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        var rows = entry.Content.Rows!;
        bool wide = rows.Count <= MaxSingle;
        if (rows.Count < MaxSingle)
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var _ in (entry.Content.Actions ?? []).Take(2))
            {
                var button = new ActionButton(view, "IslandButton", showLabel: true, id => input.Action(Key, id)) { Margin = new Thickness(6, 0, 0, 0) };
                _actions.Add(button);
                buttons.Children.Add(button);
            }
            Top(_head = new Head(view, buttons), 4);
        }

        var list = new System.Windows.Controls.Primitives.UniformGrid
        {
            Columns = wide ? 1 : 2,
            Margin = new Thickness(0, 0, wide ? 0 : -16, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        foreach (var row in rows)
        {
            var line = new DockPanel { Height = 24, Margin = new Thickness(0, 0, wide ? 0 : 16, 0) };
            var icon = new IconBox(view, 14) { Margin = new Thickness(0, 0, 9, 0) };
            var text = view.Text(12.5, Brushes.White, FontWeights.SemiBold);
            text.MinWidth = 34;
            text.TextAlignment = TextAlignment.Right;
            DockPanel.SetDock(text, Dock.Right);
            line.Children.Add(icon);
            line.Children.Add(text);
            DragBar? bar = null;
            // Dar kartta açıklama çubuktan önemlidir; yüzde zaten yazıyor.
            if (wide && row.Value is not null && view.Theme.PageWidth >= MinBarWidth)
            {
                bar = new DragBar(row.Label) { Ink = view.Accent, Width = 48, Height = 8, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(bar, Dock.Right);
                line.Children.Add(bar);
            }
            var label = view.Text(12.5, Brushes.White, FontWeights.Normal);
            var note = view.Text(11.5, ContentView.Secondary, FontWeights.Normal);
            note.Margin = new Thickness(7, 0, 8, 0);
            line.Children.Add(label);
            if (wide)
                line.Children.Add(note);
            else
                line.LastChildFill = true;
            list.Children.Add(line);
            _rows.Add((icon, label, note, bar, text));
        }
        Body.Children.Add(list);
    }

    protected override void Write(ContentEntry entry)
    {
        var c = entry.Content;
        _head?.Set(c);
        for (int i = 0; i < _actions.Count; i++)
            _actions[i].Set(c.Actions![i]);
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = c.Rows![i];
            var (icon, label, note, bar, text) = _rows[i];
            icon.Set(row.Icon, ContentView.Secondary);
            ContentView.SetText(label, row.Label);
            ContentView.SetText(note, row.Note ?? "");
            ContentView.SetText(text, row.Text);
            if (bar is not null)
                bar.Value = row.Value ?? 0;
        }
    }
}
