using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Kaydırıcılar: her biri bütünü dolan bir kutu, her yerinden tutulur.</summary>
public sealed class LevelsPage : Page
{
    private readonly Head _head;
    private readonly List<(DragBar Bar, TextBlock Label, TextBlock Value, ActionButton? Button)> _levels = [];

    public LevelsPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        Top(_head = new Head(view), 10);
        var sliders = entry.Content.Sliders!;
        bool large = sliders.Count == 1;
        var tiles = Tiles(sliders.Count, sliders.Count > 3 ? 2 : 1);
        tiles.MaxHeight = tiles.Rows * 76 + 6;
        foreach (var slider in sliders)
        {
            var bar = new DragBar(slider.Label, input, new ControlRef(Key, slider.Id)) { Fills = true, Height = double.NaN };
            var label = view.Text(large ? 14 : 12.5, ContentView.Secondary, FontWeights.Normal);
            var value = view.Text(large ? 22 : 12.5, Brushes.White, FontWeights.SemiBold);
            value.Margin = new Thickness(6, 0, 0, 0);
            bar.Dragged += v => ContentView.SetText(value, Percent(v));
            var texts = new DockPanel { Margin = new Thickness(large ? 18 : 12, 0, slider.Action is null ? 12 : large ? 62 : 42, 0), IsHitTestVisible = false };
            DockPanel.SetDock(value, Dock.Right);
            texts.Children.Add(value);
            texts.Children.Add(label);
            var cell = new Grid { Margin = new Thickness(3), Children = { bar, texts } };
            ActionButton? button = null;
            if (slider.Action is not null)
            {
                button = new ActionButton(view, large ? "IslandRoundButton" : "IslandSmallButton", showLabel: false, id => input.Action(Key, id), large ? 17 : 13)
                {
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, large ? 14 : 7, 0),
                };
                cell.Children.Add(button);
            }
            tiles.Children.Add(cell);
            _levels.Add((bar, label, value, button));
        }
        Body.Children.Add(tiles);
    }

    protected override void Write(ContentEntry entry)
    {
        _head.Set(entry.Content);
        for (int i = 0; i < _levels.Count; i++)
        {
            var slider = entry.Content.Sliders![i];
            var (bar, label, value, button) = _levels[i];
            bar.Value = slider.Value;
            ContentView.SetText(label, slider.Label);
            ContentView.SetText(value, Percent(slider.Value));
            button?.Set(slider.Action!);
        }
    }

    private static string Percent(double value) => string.Create(CultureInfo.InvariantCulture, $"%{Math.Round(value * 100)}");
}
