using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Media;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Kapak, yanında ad, sanatçı ve düğmeler; altta süre.</summary>
public sealed class MediaPage : Page
{
    private readonly IconBox _cover;
    private readonly TextBlock _title, _artist;
    private readonly SourceStrip _sources;
    private readonly TimelineBar? _timeline;
    private readonly List<ActionButton> _actions = [];

    public MediaPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        double size = view.Theme.Wide ? 84 : 66;
        _title = view.Text(view.Theme.Wide ? 17 : 15, Brushes.White, FontWeights.SemiBold);
        _title.LineHeight = view.Theme.Wide ? 22 : 19;
        _artist = view.Text(12.5, ContentView.Secondary, FontWeights.Normal);
        _title.MaxWidth = _artist.MaxWidth = view.Theme.PageWidth - size - 13;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-7, 0, 0, 0) };
        _sources = new SourceStrip(view, id => input.Action(Key, id));
        DockPanel.SetDock(_sources, Dock.Right);
        var controls = new DockPanel { Margin = new Thickness(0, 2, 0, 0), Children = { _sources, buttons } };
        foreach (var action in entry.Content.Actions ?? [])
        {
            var button = new ActionButton(view, "IslandRoundButton", showLabel: false, id => input.Action(Key, id),
                action.Id == MediaContent.ToggleAction ? 17 : 14) { Margin = new Thickness(0, 0, 4, 0) };
            _actions.Add(button);
            buttons.Children.Add(button);
        }
        var top = new DockPanel { Height = size };
        top.Children.Add(_cover = new IconBox(view, size, 12, 26) { Margin = new Thickness(0, 0, 13, 0) });
        top.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _artist, controls } });
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { top } };
        if (entry.Content.Timeline is not null)
            stack.Children.Add(_timeline = new TimelineBar(view, input, entry) { Height = 16, Margin = new Thickness(0, 9, 0, 0) });
        Body.Children.Add(stack);
    }

    protected override void Write(ContentEntry entry)
    {
        var c = entry.Content;
        _cover.Set(c.Icon, Brushes.White);
        ContentView.SetText(_title, c.Title);
        ContentView.SetText(_artist, c.Text ?? "");
        _sources.Set(c.Sources);
        if (_timeline is not null)
        {
            _timeline.Set(entry);
        }
        for (int i = 0; i < _actions.Count; i++)
            _actions[i].Set(c.Actions![i]);
    }
}
