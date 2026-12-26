using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.App.Island.Pages;

/// <summary>Büyük rakamlarla geri sayım veya kronometre.</summary>
public sealed class TimerPage : Page
{
    private readonly TextBlock _time, _title, _text;
    private readonly DragBar? _bar;
    private readonly LiveTimeline _live;
    private readonly ButtonBar? _buttons;

    public TimerPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        var c = entry.Content;
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var top = new DockPanel();
        _time = view.Text(28, Brushes.White, FontWeights.SemiBold);
        _time.FontFamily = ContentView.DisplayFont;
        _time.LineHeight = 32;
        _time.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        _title = view.Text(12, Brushes.White, FontWeights.SemiBold);
        _text = view.Text(11.5, ContentView.Secondary, FontWeights.Normal);
        _title.HorizontalAlignment = _text.HorizontalAlignment = HorizontalAlignment.Right;
        var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _text } };
        DockPanel.SetDock(side, Dock.Right);
        top.Children.Add(side);
        top.Children.Add(_time);
        stack.Children.Add(top);
        if (!c.Timeline!.Endless)
            stack.Children.Add(_bar = new DragBar(Texts.Get("name.time")) { Ink = view.Accent, Thickness = 4, Margin = new Thickness(0, 5, 0, 0) });
        if (c.Actions is not null)
            stack.Children.Add(_buttons = new ButtonBar(view, c.Actions, view.Theme.PageWidth, id => input.Action(Key, id), singleRow: true) { Margin = new Thickness(0, 7, 0, 0) });
        Body.Children.Add(stack);
        _live = new LiveTimeline(_time, c.Timeline, entry.ReceivedAt, Show);
    }

    private void Show(IslandTimeline timeline, TimeSpan position)
    {
        ContentView.SetText(_time, timeline.Label(position));
        if (_bar is not null)
            _bar.Value = timeline.FractionAt(position);
    }

    protected override void Write(ContentEntry entry)
    {
        ContentView.SetText(_title, entry.Content.Title);
        ContentView.SetText(_text, entry.Content.Text ?? "");
        _text.Visibility = entry.Content.Text is null ? Visibility.Collapsed : Visibility.Visible;
        _live.Set(entry.Content.Timeline!, entry.ReceivedAt);
        _buttons?.Set(entry.Content.Actions!);
    }
}
