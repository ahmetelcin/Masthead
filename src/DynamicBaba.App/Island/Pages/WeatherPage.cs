using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Weather;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Üstte şimdiki hava, altında sonraki saatler; büyük menüde günler de.</summary>
public sealed class WeatherPage : Page
{
    private const int SmallHours = 6;
    private const string Source = "Open-Meteo.com";

    private readonly IconBox _icon;
    private readonly TextBlock _degrees, _name, _place;
    private readonly List<(StackPanel Root, TextBlock Time, IconBox Icon, TextBlock Degrees)> _hours = [];
    private readonly List<(DockPanel Root, TextBlock Day, IconBox Icon, TextBlock Name, TextBlock Degrees)> _days = [];

    public WeatherPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        bool wide = view.Theme.Wide;
        _icon = new IconBox(view, wide ? 36 : 26) { Margin = new Thickness(0, 0, wide ? 12 : 9, 0) };
        _degrees = view.Text(wide ? 40 : 26, Brushes.White, FontWeights.SemiBold);
        _degrees.FontFamily = ContentView.DisplayFont;
        _degrees.Margin = new Thickness(0, 0, wide ? 14 : 10, 0);
        _name = view.Text(wide ? 14 : 12.5, Brushes.White, FontWeights.SemiBold);
        _place = view.Text(wide ? 12 : 11, ContentView.Secondary, FontWeights.Normal);
        var now = new DockPanel { Height = wide ? 52 : 36 };
        if (wide)
        {
            // Verinin lisansı kaynağın yazılmasını ister.
            var source = view.Text(10.5, ContentView.Secondary, FontWeights.Normal, Source);
            source.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(source, Dock.Right);
            now.Children.Add(source);
        }
        now.Children.Add(_icon);
        now.Children.Add(_degrees);
        now.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _name, _place } });
        Top(now, wide ? 10 : 6);

        int count = wide ? WeatherContent.HourCount : SmallHours;
        var hours = new UniformGrid { Rows = 1, Columns = count };
        for (int i = 0; i < count; i++)
        {
            var time = Centered(wide ? 11 : 10, ContentView.Secondary);
            var icon = new IconBox(view, wide ? 16 : 13) { Margin = new Thickness(0, wide ? 5 : 3, 0, wide ? 5 : 3), HorizontalAlignment = HorizontalAlignment.Center };
            var degrees = Centered(wide ? 12.5 : 11.5, Brushes.White);
            var hour = new StackPanel { Children = { time, icon, degrees } };
            hours.Children.Add(hour);
            _hours.Add((hour, time, icon, degrees));
        }
        if (!wide)
        {
            Body.Children.Add(hours);
            return;
        }
        Top(new Border { Child = hours, Background = ContentView.Tile, CornerRadius = new CornerRadius(12), Padding = new Thickness(4, 8, 4, 8) }, 8);
        var days = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
        for (int i = 0; i < WeatherContent.DayCount; i++)
        {
            var day = view.Text(12.5, Brushes.White, FontWeights.SemiBold);
            day.Width = 92;
            var icon = new IconBox(view, 14) { Margin = new Thickness(0, 0, 10, 0) };
            var degrees = view.Text(12.5, Brushes.White, FontWeights.Normal);
            DockPanel.SetDock(degrees, Dock.Right);
            var name = view.Text(12, ContentView.Secondary, FontWeights.Normal);
            var row = new DockPanel { Height = 24, Children = { degrees, day, icon, name } };
            days.Children.Add(row);
            _days.Add((row, day, icon, name, degrees));
        }
        Body.Children.Add(days);
    }

    private TextBlock Centered(double size, Brush ink)
    {
        var text = View.Text(size, ink, FontWeights.Normal);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        return text;
    }

    protected override void Write(ContentEntry entry)
    {
        var (c, weather) = (entry.Content, entry.Content.Weather!);
        _icon.Set(c.Icon, Brushes.White);
        ContentView.SetText(_degrees, c.Title);
        ContentView.SetText(_name, c.Text ?? "");
        ContentView.SetText(_place, $"{weather.Place} · {weather.Feels}");
        for (int i = 0; i < _hours.Count; i++)
        {
            var row = i < weather.Hours.Count ? weather.Hours[i] : null;
            _hours[i].Root.Visibility = row is null ? Visibility.Hidden : Visibility.Visible;
            if (row is null)
                continue;
            ContentView.SetText(_hours[i].Time, row.Label);
            _hours[i].Icon.Set(row.Icon, Brushes.White);
            ContentView.SetText(_hours[i].Degrees, row.Text);
        }
        for (int i = 0; i < _days.Count; i++)
        {
            var row = i < weather.Days.Count ? weather.Days[i] : null;
            _days[i].Root.Visibility = row is null ? Visibility.Collapsed : Visibility.Visible;
            if (row is null)
                continue;
            ContentView.SetText(_days[i].Day, row.Label);
            _days[i].Icon.Set(row.Icon, Brushes.White);
            ContentView.SetText(_days[i].Name, row.Note ?? "");
            ContentView.SetText(_days[i].Degrees, row.Text);
        }
    }
}
