using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;

namespace Masthead.App.Island.Pages;

/// <summary>İkinci menü: başlık, uzun metin veya resim ve düğmeler. Boyu içeriğine göredir.</summary>
public sealed class DetailPage : Page
{
    private readonly TextBlock? _title, _text;
    private readonly LongText? _long;
    private readonly Image? _image;
    private readonly ButtonBar? _buttons;

    public ReplyBox? Reply { get; }

    public DetailPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        Root.Height = double.NaN;
        var c = entry.Content;
        var stack = new StackPanel();
        if (c.Title.Length > 0)
        {
            stack.Children.Add(_title = view.Text(13, Brushes.White, FontWeights.SemiBold));
            _title.MaxWidth = view.Theme.PageWidth;
        }
        if (c.Text is not null)
        {
            _text = view.Text(12, ContentView.Secondary, FontWeights.Normal);
            _text.MaxWidth = view.Theme.PageWidth;
            _text.TextWrapping = TextWrapping.Wrap;
            _text.LineHeight = 16;
            _text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            // Çok düğme varken metin kısalır, menü pencereye sığar.
            bool many = c.Actions?.Count(a => !a.IconOnly) > (c.Reply is null ? 4 : 2);
            _text.MaxHeight = view.Theme.Wide ? many ? c.Reply is null ? 64 : 32 : 112 : many ? 32 : 64;
            _text.Margin = new Thickness(0, 2, 0, 0);
            stack.Children.Add(_text);
        }
        if (c.LongText is not null)
            stack.Children.Add(_long = new LongText(view, view.Theme.PageWidth, view.Theme.Wide ? 170 : 150) { Margin = new Thickness(0, stack.Children.Count > 0 ? 6 : 0, 0, 0) });
        if (c.Icon?.Png is not null)
        {
            stack.Children.Add(_image = new Image
            {
                MaxWidth = view.Theme.PageWidth,
                MaxHeight = view.Theme.Wide ? 130 : 84,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 6, 0, 0),
            });
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        }
        if (c.Actions is not null)
        {
            _buttons = new ButtonBar(view, c.Actions, view.Theme.PageWidth, id => input.Action(Key, id), maxRows: view.Theme.Wide ? int.MaxValue : 3) { Margin = new Thickness(0, stack.Children.Count > 0 ? 8 : 0, 0, 0) };
            stack.Children.Add(_buttons);
        }
        if (c.Reply is not null)
            stack.Children.Add(Reply = new ReplyBox(view, input, Key, c.Reply) { Margin = new Thickness(0, stack.Children.Count > 0 ? 6 : 0, 0, 0) });
        Body.Children.Add(stack);
    }

    protected override void Write(ContentEntry entry)
    {
        var c = entry.Content;
        if (_title is not null)
            ContentView.SetText(_title, c.Title);
        if (_text is not null)
            ContentView.SetText(_text, c.Text!);
        _long?.Set(c.LongText!);
        if (_image is not null)
            _image.Source = View.Image(c.Icon!.Png);
        _buttons?.Set(c.Actions!);
    }
}
