using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.App.Island;

/// <summary>Simge veya köşeleri yuvarlatılmış resim; yalnızca değişince yeniden çözülür.</summary>
/// <param name="radius">Resmin köşesi; verilirse simge de aynı biçimde bir kutuda durur.</param>
/// <param name="glyphSize">Simgenin kutu içindeki boyu.</param>
public sealed class IconBox(ContentView view, double size, double radius = 0, double glyphSize = 0) : Decorator
{
    private IslandIcon? _icon;
    private Brush? _ink;

    public void Set(IslandIcon? icon, Brush ink)
    {
        if (_ink == ink && _icon?.Glyph == icon?.Glyph && ReferenceEquals(_icon?.Png, icon?.Png))
            return;
        _icon = icon;
        _ink = ink;
        Child = Create(icon, ink);
        Width = Height = size;
        Visibility = Child is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private Border? Create(IslandIcon? icon, Brush ink)
    {
        if (view.Image(icon?.Png) is { } image)
        {
            var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            brush.Freeze();
            return new Border { Background = brush, CornerRadius = new CornerRadius(radius > 0 ? radius : size / 5) };
        }
        if (icon?.Glyph is not { } glyph)
            return null;
        var text = view.Glyph(glyph, glyphSize > 0 ? glyphSize : size, ink);
        return new Border { Child = text, Background = radius > 0 ? ContentView.Tile : null, CornerRadius = new CornerRadius(radius) };
    }
}

public sealed class ActionButton : Button
{
    private readonly IconBox _icon;
    private readonly TextBlock? _label;
    private readonly ContentView _view;
    private IslandAction? _action;

    public ActionButton(ContentView view, string style, bool showLabel, Action<string> onClick, double iconSize = 12)
    {
        _view = view;
        Style = (Style)Application.Current.FindResource(style);
        // Dar düğmede ad kesilmesin, üç noktayla kısalsın.
        var row = new DockPanel { HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(_icon = new IconBox(view, iconSize));
        if (showLabel)
            row.Children.Add(_label = view.Text(12, Brushes.White, FontWeights.SemiBold));
        Content = row;
        Click += (_, _) => onClick(_action!.Id);
    }

    public void Set(IslandAction action)
    {
        if (_action == action)
            return;
        _action = action;
        var ink = action.Selected ? Brushes.Black : Brushes.White;
        _icon.Set(action.Icon, ink);
        if (_label is not null)
        {
            ContentView.SetText(_label, action.Label);
            _label.Foreground = ink;
            _label.Margin = new Thickness(action.Icon is null ? 0 : 6, 0, 0, 0);
        }
        if (action.Selected)
            Background = _view.Accent;
        else
            ClearValue(BackgroundProperty);
        // İçeriği panel olduğu için buton adını kendisi çıkaramaz.
        AutomationProperties.SetName(this, action.Label);
        // Yalnızca simgesi görünen düğmenin ne olduğu, üstünde durunca yazar.
        ToolTip = _label is null ? action.Label : null;
        AutomationProperties.SetItemStatus(this, action.Selected ? Texts.Get("name.selected") : "");
    }
}
