using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Özel düzeni olmayan içerik ve okunmamış bildirim.</summary>
public sealed class PlainPage : Page
{
    private readonly IconBox _icon;
    private readonly TextBlock _title;
    private readonly TextBlock? _text;
    private readonly DragBar? _progress;
    private readonly TimelineBar? _timeline;
    private readonly List<ActionButton> _actions = [];

    public PlainPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        var c = entry.Content;
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var top = new DockPanel();
        top.Children.Add(_icon = new IconBox(view, 34, 10, 16) { Margin = new Thickness(0, 0, 11, 0), VerticalAlignment = VerticalAlignment.Top });
        _title = view.Text(13.5, Brushes.White, FontWeights.SemiBold);
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title } };
        if (c.Text is not null)
        {
            _text = view.Text(12, ContentView.Secondary, FontWeights.Normal);
            _text.TextWrapping = TextWrapping.Wrap;
            _text.LineHeight = 16;
            _text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            _text.MaxHeight = c.Timeline is not null || c.Progress is not null ? 16 : c.Actions is null ? 64 : 32;
            _text.Margin = new Thickness(0, 2, 0, 0);
            lines.Children.Add(_text);
        }
        top.Children.Add(lines);
        stack.Children.Add(top);
        if (c.Timeline is not null)
            stack.Children.Add(_timeline = new TimelineBar(view, input, entry) { Margin = new Thickness(0, 8, 0, 0) });
        else if (c.Progress is not null)
            stack.Children.Add(_progress = new DragBar("İlerleme") { Ink = view.Accent, Thickness = 4, Margin = new Thickness(0, 8, 0, 0) });
        if (c.Actions is not null)
        {
            var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0), MaxHeight = 28 };
            foreach (var action in c.Actions)
            {
                var button = new ActionButton(view, "IslandButton", !action.IconOnly, id => input.Action(Key, id)) { Margin = new Thickness(0, 4, 8, 0) };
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
        _icon.Set(c.Icon, Brushes.White);
        ContentView.SetText(_title, c.Title);
        if (_text is not null)
            ContentView.SetText(_text, c.Text!);
        if (_progress is not null)
            _progress.Value = c.Progress!.Value;
        _timeline?.Set(entry);
        for (int i = 0; i < _actions.Count; i++)
            _actions[i].Set(c.Actions![i]);
    }
}
