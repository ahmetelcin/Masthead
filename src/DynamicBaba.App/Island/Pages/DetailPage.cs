using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island.Pages;

/// <summary>İkinci menü: başlık, uzun metin ve düğmeler. Boyu içeriğine göredir.</summary>
public sealed class DetailPage : Page
{
    private readonly TextBlock? _title, _text;
    private readonly List<ActionButton> _actions = [];

    public DetailPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        Root.Height = double.NaN;
        var c = entry.Content;
        var stack = new StackPanel();
        if (c.Title.Length > 0)
            stack.Children.Add(_title = view.Text(13, Brushes.White, FontWeights.SemiBold));
        if (c.Text is not null)
        {
            _text = view.Text(12, ContentView.Secondary, FontWeights.Normal);
            _text.MaxWidth = view.Theme.PageWidth;
            _text.TextWrapping = TextWrapping.Wrap;
            _text.LineHeight = 16;
            _text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            _text.MaxHeight = 64;
            _text.Margin = new Thickness(0, 2, 0, 0);
            stack.Children.Add(_text);
        }
        if (c.Actions is not null)
        {
            var buttons = new WrapPanel { Margin = new Thickness(0, stack.Children.Count > 0 ? 4 : -4, 0, 0), MaxHeight = 52 };
            foreach (var action in c.Actions)
            {
                var button = new ActionButton(view, "IslandButton", !action.IconOnly, id => input.Action(Key, id)) { Margin = new Thickness(0, 4, 6, 0) };
                _actions.Add(button);
                buttons.Children.Add(button);
            }
            stack.Children.Add(buttons);
        }
        Body.Children.Add(stack);
    }

    protected override void Write(ContentEntry entry)
    {
        var c = entry.Content;
        if (_title is not null)
            ContentView.SetText(_title, c.Title);
        if (_text is not null)
            ContentView.SetText(_text, c.Text!);
        for (int i = 0; i < _actions.Count; i++)
            _actions[i].Set(c.Actions![i]);
    }
}
