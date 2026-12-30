using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Updates;

namespace Masthead.App.Island;

/// <summary>Büyük menünün ana sayfasının altı: yeni sürüm varken menü bu satır kadar uzar.</summary>
internal sealed class UpdateBar
{
    private readonly TextBlock _title = new() { Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _text = new() { FontSize = 11.5, Foreground = ContentView.Secondary, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private UpdateOffer? _shown;

    public UpdateBar(ContentView view, IslandInput input)
    {
        foreach (var (action, name) in new[] { (UpdateNotice.InstallAction, Texts.Get("update.now")), (UpdateNotice.NewsAction, Texts.Get("update.notes")), (UpdateNotice.LaterAction, Texts.Get("update.later")) })
        {
            var button = new ActionButton(view, "IslandButton", showLabel: true, id => input.Action(new ContentKey(UpdateNotice.ModuleId, UpdateNotice.MenuId), id), 12)
                { Margin = new Thickness(6, 0, 0, 0) };
            button.Set(new IslandAction(action, name));
            _buttons.Children.Add(button);
        }
        DockPanel.SetDock(_buttons, Dock.Right);
        Root = new Border
        {
            Background = ContentView.Tile,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(12, 8, 10, 9),
            Margin = new Thickness(0, 8, 0, 0),
            Visibility = Visibility.Collapsed,
            Child = new DockPanel { Children = { _buttons, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _text } } } },
        };
    }

    public Border Root { get; }

    public void Set(UpdateOffer? offer)
    {
        if (offer == _shown)
            return;
        _shown = offer;
        Root.Visibility = offer is null ? Visibility.Collapsed : Visibility.Visible;
        if (offer is null)
            return;
        _title.Text = Texts.Format("update.title", ("version", offer.Version));
        _text.Text = offer.Text;
        _buttons.Visibility = offer.Busy ? Visibility.Collapsed : Visibility.Visible;
    }
}
