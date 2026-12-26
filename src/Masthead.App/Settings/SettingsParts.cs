using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Masthead.App.Settings;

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

    /// <summary>Tek satırlık kutu ve yanında düğmesi. Enter da düğmeye basar.</summary>
    /// <param name="submit">Yazılanı alır; kabul etmezse nedenini döndürür.</param>
    public static StackPanel Field(string name, string button, Func<string, string?> submit, string text = "")
    {
        var box = new TextBox
        {
            Text = text,
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            Background = Brushes.Transparent,
            BorderThickness = default,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(box, name);
        var error = Note("");
        error.Visibility = Visibility.Collapsed;
        void Submit()
        {
            if (submit(box.Text) is not { } reason)
                return;
            error.Text = reason;
            error.Visibility = Visibility.Visible;
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
                Submit();
        };
        var send = TextButton(button, Submit);
        send.Margin = new Thickness(8, 0, 4, 0);
        var frame = new Border
        {
            Child = box,
            Height = 34,
            CornerRadius = new CornerRadius(17),
            Padding = new Thickness(12, 0, 12, 0),
            Background = new SolidColorBrush(Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF)),
        };
        DockPanel.SetDock(send, Dock.Right);
        return Stack(new DockPanel { Margin = new Thickness(4, 0, 0, 0), Children = { send, frame } }, error);
    }

    public static Button TextButton(string text, Action click)
    {
        var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 6, 0, 4) };
        button.SetResourceReference(FrameworkElement.StyleProperty, "TextButton");
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Önizlemenin durduğu koyu zemin.</summary>
    public static Border Box(UIElement child) => new()
    {
        Child = child,
        CornerRadius = new CornerRadius(14),
        Background = new SolidColorBrush(Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF)),
        Padding = new Thickness(12, 10, 12, 8),
        Margin = new Thickness(4, 4, 4, 4),
    };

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
