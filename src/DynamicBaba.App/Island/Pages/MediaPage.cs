using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Media;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Kapak, yanında ad, sanatçı ve düğmeler; altta süre.</summary>
public sealed class MediaPage : Page
{
    private const double Cover = 66;

    private readonly IconBox _cover;
    private readonly TextBlock _title, _artist;
    private readonly TimelineBar? _timeline;
    private readonly List<ActionButton> _actions = [];

    public MediaPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        _title = view.Text(15, Brushes.White, FontWeights.SemiBold);
        _title.LineHeight = 19;
        _artist = view.Text(12.5, ContentView.Secondary, FontWeights.Normal);
        _title.MaxWidth = _artist.MaxWidth = view.Theme.PageWidth - Cover - 13;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-7, 2, 0, 0) };
        foreach (var action in entry.Content.Actions ?? [])
        {
            var button = new ActionButton(view, "IslandRoundButton", showLabel: action.Id == MediaContent.SourceAction, id => input.Action(Key, id),
                action.Id == MediaContent.ToggleAction ? 17 : action.Id == MediaContent.SourceAction ? 10 : 14) { Margin = new Thickness(0, 0, 4, 0) };
            if (action.Id == MediaContent.SourceAction)
            {
                // Adı da görünen geniş düğme: hangi uygulamanın çaldığını söyler, basınca sıradakine geçer.
                (button.Width, button.Height, button.MaxWidth) = (double.NaN, 22, 104);
                button.Padding = new Thickness(9, 0, 9, 0);
                button.Margin = new Thickness(6, 0, 0, 0);
            }
            _actions.Add(button);
            buttons.Children.Add(button);
        }
        var top = new DockPanel { Height = Cover };
        top.Children.Add(_cover = new IconBox(view, Cover, 12, 26) { Margin = new Thickness(0, 0, 13, 0) });
        top.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _artist, buttons } });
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
        if (_timeline is not null)
        {
            _timeline.Ink = View.Accent(c.Icon);
            _timeline.Set(entry);
        }
        for (int i = 0; i < _actions.Count; i++)
            _actions[i].Set(c.Actions![i]);
    }
}
