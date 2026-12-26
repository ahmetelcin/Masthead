using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DynamicBaba.App.Settings;

/// <summary>Bölümlerin ortak parçaları.</summary>
internal static class SettingsParts
{
    public static StackPanel Stack(params ReadOnlySpan<UIElement> children)
    {
        var stack = new StackPanel();
        foreach (var child in children)
            stack.Children.Add(child);
        return stack;
    }

    public static TextBlock Heading(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 16, 0, 9) };

    public static TextBlock Note(string text) => new() { Text = text, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 8, 4, 4) };

    public static Button TextButton(string text, Action click)
    {
        var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 6, 0, 4) };
        button.SetResourceReference(FrameworkElement.StyleProperty, "TextButton");
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Önizlemenin durduğu koyu zemin.</summary>
    public static Border Stage(UIElement child, double height) => new()
    {
        Child = child,
        Height = height,
        CornerRadius = new CornerRadius(18),
        Background = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)),
        Margin = new Thickness(4, 0, 4, 8),
    };

    public static UniformGrid Tiles(int columns, IEnumerable<SettingsTile> tiles)
    {
        var grid = new UniformGrid { Columns = columns };
        foreach (var tile in tiles)
            grid.Children.Add(tile);
        return grid;
    }

    /// <summary>Tek seçim. Ekran okuyucu her seçeneği grubun adıyla okur.</summary>
    public static WrapPanel Chips<T>(string group, IEnumerable<(T Value, string Name)> items, T selected, Action<T> set)
    {
        var panel = new WrapPanel { Margin = new Thickness(4, 0, 0, 0) };
        foreach (var (value, name) in items)
        {
            var chip = new RadioButton { Content = name, IsChecked = Equals(value, selected) };
            chip.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
            AutomationProperties.SetName(chip, $"{group}: {name}");
            chip.Checked += (_, _) => set(value);
            panel.Children.Add(chip);
        }
        return panel;
    }

    /// <summary>Bölümün içinde iki görünüm arasında geçiş.</summary>
    public static WrapPanel Segments<T>(string group, IEnumerable<(T Value, string Name)> items, T selected, Action<T> set)
    {
        var panel = Chips(group, items, selected, set);
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Margin = new Thickness(7, 0, 0, 5);
        return panel;
    }
}
