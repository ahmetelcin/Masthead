using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.App.Island;

/// <summary>Bildirim hapı: yuvarlak kutuda simge, başlık ve en fazla iki satır metin; değer varsa çubuk.</summary>
public sealed class NoticeView
{
    private const double IconSize = 30;

    private readonly (bool Text, bool Progress) _shape;
    private readonly IconBox _icon;
    private readonly TextBlock _title;
    private readonly TextBlock? _text;
    private readonly DragBar? _bar;

    public NoticeView(ContentView view, IslandContent content)
    {
        _shape = ShapeOf(content);
        _icon = new IconBox(view, IconSize, 9, 15) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        _title = view.Text(13, Brushes.White, FontWeights.SemiBold);
        if (_shape.Text)
            _text = view.Text(12, ContentView.Secondary, FontWeights.Normal);

        FrameworkElement lines;
        if (_shape.Progress)
        {
            var head = new DockPanel();
            DockPanel.SetDock(_title, Dock.Right);
            head.Children.Add(_title);
            if (_text is not null)
            {
                _text.MaxWidth = 130;
                head.Children.Add(_text);
            }
            _bar = new DragBar(Texts.Get("name.level")) { Ink = view.Accent, Smooth = true, Thickness = 4, Height = 8, Margin = new Thickness(0, 4, 0, 0) };
            lines = new StackPanel { Width = 180, Children = { head, _bar } };
        }
        else
        {
            var stack = new StackPanel { MinWidth = 110, Children = { _title } };
            if (_text is not null)
            {
                _text.TextWrapping = TextWrapping.Wrap;
                _text.LineHeight = 16;
                _text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                _text.MaxHeight = 32;
                _text.Margin = default;
                stack.Children.Add(_text);
            }
            lines = stack;
        }
        lines.VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { _icon, lines } };
        Root = ContentView.Root(row, new Thickness(8, 7, 18, 7));
        Write(content);
    }

    public FrameworkElement Root { get; }

    /// <returns>Biçim farklıysa <c>false</c>: yeniden kurulmalı.</returns>
    public bool TryUpdate(IslandContent content)
    {
        if (ShapeOf(content) != _shape)
            return false;
        Write(content);
        return true;
    }

    private static (bool, bool) ShapeOf(IslandContent content) => (content.Text is not null, content.Progress is not null);

    private void Write(IslandContent content)
    {
        _icon.Set(content.Icon ?? new IslandIcon("\uEA8F"), Brushes.White);
        ContentView.SetText(_title, content.Title);
        if (_text is not null)
            ContentView.SetText(_text, content.Text!);
        if (_bar is not null)
            _bar.Value = content.Progress!.Value;
    }
}
