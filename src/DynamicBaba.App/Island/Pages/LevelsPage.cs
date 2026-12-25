using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island.Pages;

/// <summary>İnce kaydırıcılar, iki sütun. Addaki simge sesi kapatır.</summary>
public sealed class LevelsPage : Page
{
    private const double Gap = 22;

    private readonly List<(DragBar Bar, TextBlock Label, TextBlock Value, ActionButton? Button)> _levels = [];

    public LevelsPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        var sliders = entry.Content.Sliders!;
        bool wide = sliders.Count <= 2;
        var grid = new System.Windows.Controls.Primitives.UniformGrid
        {
            Columns = wide ? 1 : 2,
            Margin = new Thickness(0, 0, wide ? 0 : -Gap, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        foreach (var slider in sliders)
        {
            var bar = new DragBar(slider.Label, input, new ControlRef(Key, slider.Id)) { Height = 13 };
            var label = view.Text(12, ContentView.Secondary, FontWeights.Normal);
            var value = view.Text(12, Brushes.White, FontWeights.SemiBold);
            bar.Dragged += v => ContentView.SetText(value, Percent(v));
            var line = new DockPanel { Height = 18 };
            DockPanel.SetDock(value, Dock.Right);
            line.Children.Add(value);
            ActionButton? button = null;
            if (slider.Action is not null)
            {
                button = new ActionButton(view, "IslandSmallButton", showLabel: false, id => input.Action(Key, id), 12) { Margin = new Thickness(-3, 0, 3, 0) };
                line.Children.Add(button);
            }
            line.Children.Add(label);
            grid.Children.Add(new StackPanel { Margin = new Thickness(0, 0, wide ? 0 : Gap, 0), Children = { line, bar } });
            _levels.Add((bar, label, value, button));
        }
        Body.Children.Add(grid);
        // Dört satır (Aux da ekliyse) sıkışır, üçü ferah durur.
        foreach (FrameworkElement cell in grid.Children)
            cell.Height = Math.Min(32, Math.Floor(view.Theme.PageHeight / Math.Ceiling(sliders.Count / (double)grid.Columns)));
    }

    protected override void Write(ContentEntry entry)
    {
        for (int i = 0; i < _levels.Count; i++)
        {
            var slider = entry.Content.Sliders![i];
            var (bar, label, value, button) = _levels[i];
            bar.Value = slider.Value;
            bar.Ink = slider.Action?.Selected == true ? ContentView.Secondary : Brushes.White;
            ContentView.SetText(label, slider.Label);
            ContentView.SetText(value, Percent(slider.Value));
            // Kapalı ses beyaz kutuyla değil, simgesi ve soluk çubuğuyla belli olur.
            button?.Set(slider.Action! with { Selected = false });
        }
    }

    private static string Percent(double value) => string.Create(CultureInfo.InvariantCulture, $"%{Math.Round(value * 100)}");
}
