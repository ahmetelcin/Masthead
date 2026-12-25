using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island;

/// <summary>Bildirim hapı: yuvarlak kutuda simge, başlık ve en fazla iki satır metin; değer varsa çubuk.</summary>
public sealed class NoticeView
{
    private const double IconSize = 40;

    private readonly (bool Text, bool Progress) _shape;
    private readonly IconBox _icon;
    private readonly TextBlock _title;
    private readonly TextBlock? _text;
    private readonly DragBar? _bar;

    public NoticeView(ContentView view, IslandContent content)
    {
        _shape = ShapeOf(content);
        _icon = new IconBox(view, IconSize, 12, 19) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        _title = view.Text(14, Brushes.White, FontWeights.SemiBold);
        if (_shape.Text)
            _text = view.Text(12.5, ContentView.Secondary, FontWeights.Normal);

        FrameworkElement lines;
        if (_shape.Progress)
        {
            var head = new DockPanel();
            DockPanel.SetDock(_title, Dock.Right);
            head.Children.Add(_title);
            if (_text is not null)
            {
                _text.MaxWidth = 170;
                head.Children.Add(_text);
            }
            _bar = new DragBar("Düzey") { Thickness = 6, Height = 10, Margin = new Thickness(0, 6, 0, 0) };
            lines = new StackPanel { Width = 230, Children = { head, _bar } };
        }
        else
        {
            var stack = new StackPanel { MinWidth = 150, Children = { _title } };
            if (_text is not null)
            {
                _text.TextWrapping = TextWrapping.Wrap;
                _text.LineHeight = 16;
                _text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                _text.MaxHeight = 32;
                _text.Margin = new Thickness(0, 1, 0, 0);
                stack.Children.Add(_text);
            }
            lines = stack;
        }
        lines.VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { _icon, lines } };
        Root = ContentView.Root(row, new Thickness(9, 9, 22, 9));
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
