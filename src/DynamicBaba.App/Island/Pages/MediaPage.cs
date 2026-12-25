using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Media;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Büyük kapak, süre ve ortada yuvarlak oynat düğmesi.</summary>
public sealed class MediaPage : Page
{
    private readonly IconBox _cover;
    private readonly TextBlock _title, _artist;
    private readonly TimelineBar? _timeline;
    private readonly List<ActionButton> _actions = [];

    public MediaPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        var top = new DockPanel { Height = 84 };
        top.Children.Add(_cover = new IconBox(view, 84, 16, 34) { Margin = new Thickness(0, 0, 16, 0) });
        _title = view.Text(19, Brushes.White, FontWeights.SemiBold);
        _title.FontFamily = ContentView.DisplayFont;
        _artist = view.Text(14, ContentView.Secondary, FontWeights.Normal);
        _artist.Margin = new Thickness(0, 2, 0, 0);
        top.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _artist } });
        Top(top, 10);
        if (entry.Content.Timeline is not null)
            Top(_timeline = new TimelineBar(view, input, entry) { Height = 16 }, 8);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
        foreach (var action in entry.Content.Actions ?? [])
        {
            bool main = action.Id == MediaContent.ToggleAction;
            var button = new ActionButton(view, main ? "IslandPlayButton" : "IslandRoundButton", showLabel: false,
                id => input.Action(Key, id), main ? 18 : 17, onLight: main) { Margin = new Thickness(9, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            _actions.Add(button);
            buttons.Children.Add(button);
        }
        Body.Children.Add(buttons);
    }

    protected override void Write(ContentEntry entry)
    {
        var c = entry.Content;
        _cover.Set(c.Icon, Brushes.White);
        ContentView.SetText(_title, c.Title);
        ContentView.SetText(_artist, c.Text ?? "");
        if (_timeline is not null)
        {
            _timeline.Ink = View.Accent(c.Icon);
            _timeline.Set(entry);
        }
        for (int i = 0; i < _actions.Count; i++)
            _actions[i].Set(c.Actions![i]);
    }
}
