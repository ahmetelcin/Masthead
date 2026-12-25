using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island.Pages;

/// <summary>
/// Tek bakışta okunacak dev bir değer. Değerli satır varsa ilki büyür, kalanları altta kutu olur;
/// yoksa başlığın kendisi büyür (saat).
/// </summary>
public sealed class NumberPage : Page
{
    private readonly int _main;
    private readonly TextBlock _number, _caption;
    private readonly DragBar? _bar;
    private readonly List<(int Row, TextBlock Label, TextBlock Text)> _others = [];

    public NumberPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        var rows = entry.Content.Rows ?? [];
        _main = rows.ToList().FindIndex(r => r.Value is not null);
        bool alone = _main < 0;
        _number = view.Text(alone ? 72 : 50, Brushes.White, FontWeights.SemiBold);
        _number.FontFamily = ContentView.DisplayFont;
        _number.MaxWidth = view.Theme.PageWidth;
        _number.LineHeight = alone ? 80 : 56;
        _number.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        _caption = view.Text(alone ? 16 : 13.5, ContentView.Secondary, FontWeights.Normal);
        _caption.MaxWidth = view.Theme.PageWidth;
        if (alone)
        {
            Body.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _number, _caption } });
            return;
        }

        _caption.MaxWidth = 170;
        _caption.TextAlignment = TextAlignment.Right;
        _caption.VerticalAlignment = VerticalAlignment.Bottom;
        _caption.Margin = new Thickness(0, 0, 0, 8);
        var top = new DockPanel { Height = 56 };
        DockPanel.SetDock(_caption, Dock.Right);
        top.Children.Add(_caption);
        top.Children.Add(_number);
        Top(top, 8);
        Top(_bar = new DragBar("Düzey") { Thickness = 12, Height = 12 }, 16);

        var others = Enumerable.Range(0, rows.Count).Where(i => i != _main).Take(4).ToArray();
        if (others.Length == 0)
            return;
        var tiles = Tiles(others.Length, others.Length > 1 ? 2 : 1);
        foreach (int i in others)
        {
            var label = view.Text(12, ContentView.Secondary, FontWeights.Normal);
            var text = view.Text(15, Brushes.White, FontWeights.SemiBold);
            tiles.Children.Add(Tile(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0), Children = { label, text } }));
            _others.Add((i, label, text));
        }
        Body.Children.Add(tiles);
    }

    protected override void Write(ContentEntry entry)
    {
        var c = entry.Content;
        if (_main < 0)
        {
            ContentView.SetText(_number, c.Title);
            ContentView.SetText(_caption, c.Text ?? "");
            return;
        }
        var main = c.Rows![_main];
        ContentView.SetText(_number, main.Text);
        ContentView.SetText(_caption, c.Text is null ? main.Label : $"{main.Label}\n{c.Text}");
        _bar!.Value = main.Value!.Value;
        foreach (var (row, label, text) in _others)
        {
            ContentView.SetText(label, c.Rows[row].Label);
            ContentView.SetText(text, c.Rows[row].Text);
        }
    }
}
