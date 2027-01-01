using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.App.Island.Pages;

/// <summary>Simge düğmeleri ve onların altında tek kaydırıcı. Açık olan parlar. Düğmenin adı, yer varsa altında, yoksa üstüne gelince yazar.</summary>
public sealed class ControlsPage : Page
{
    private const double NameWidth = 58;

    private readonly List<(ActionButton Button, TextBlock Label)> _buttons = [];
    private readonly DragBar? _bar;
    private readonly TextBlock? _value;

    public ControlsPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        bool named = view.Theme.Wide && view.Theme.PageWidth / entry.Content.Actions!.Count >= NameWidth;
        var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(-3, 0, -3, 0) };
        foreach (var _ in entry.Content.Actions!)
        {
            var button = new ActionButton(view, "IslandTileButton", showLabel: false, id => input.Action(Key, id), 15) { Height = 34, Margin = new Thickness(3, 0, 3, 0) };
            var label = view.Text(10, ContentView.Secondary, FontWeights.Normal);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new Thickness(0, 4, 0, 0);
            label.Visibility = named ? Visibility.Visible : Visibility.Collapsed;
            tiles.Children.Add(new StackPanel { Children = { button, label } });
            _buttons.Add((button, label));
        }
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { tiles } };
        if (entry.Content.Sliders is [var slider, ..])
        {
            var icon = view.Glyph("\uE706", 13, ContentView.Secondary);
            icon.Margin = new Thickness(0, 0, 9, 0);
            _bar = new DragBar(slider.Label, input, new ControlRef(Key, slider.Id)) { Ink = view.Accent };
            _value = view.Text(12, Brushes.White, FontWeights.SemiBold);
            _value.MinWidth = 40;
            _value.TextAlignment = TextAlignment.Right;
            _bar.Dragged += v => ContentView.SetText(_value, Percent(v));
            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(_value, Dock.Right);
            stack.Children.Add(new DockPanel { Margin = new Thickness(0, 11, 0, 0), Children = { icon, _value, _bar } });
        }
        Body.Children.Add(stack);
    }

    protected override void Write(ContentEntry entry)
    {
        for (int i = 0; i < _buttons.Count; i++)
        {
            _buttons[i].Button.Set(entry.Content.Actions![i]);
            ContentView.SetText(_buttons[i].Label, entry.Content.Actions[i].Label);
        }
        if (_bar is null)
            return;
        _bar.Value = entry.Content.Sliders![0].Value;
        ContentView.SetText(_value!, Percent(_bar.Value));
    }

    private static string Percent(double value) => Phrases.Percent((int)Math.Round(value * 100));
}
