using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace DynamicBaba.App.Settings;

/// <summary>Basınca açılıp kapanan kutu.</summary>
internal sealed class SettingsTile : ToggleButton
{
    private readonly TextBlock _note = new() { FontSize = 11, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis };

    public SettingsTile(string name, string? glyph, bool on, Action<bool> set)
    {
        SetResourceReference(StyleProperty, "Tile");
        AutomationProperties.SetName(this, name);
        var row = new DockPanel();
        if (glyph is not null)
        {
            var icon = new TextBlock { Text = glyph, FontSize = 16, Width = 26, VerticalAlignment = VerticalAlignment.Center };
            icon.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
            row.Children.Add(icon);
        }
        row.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis }, _note },
        });
        Content = row;
        Note = null;
        IsChecked = on;
        // Click değil: ekran okuyucu kutuyu tıklamadan değiştirir.
        Checked += (_, _) => set(true);
        Unchecked += (_, _) => set(false);
    }

    public string? Note
    {
        set
        {
            _note.Text = value ?? "";
            _note.Visibility = value is null ? Visibility.Collapsed : Visibility.Visible;
            ToolTip = value; // Sığmayıp kesilirse tamamı okunabilsin.
            AutomationProperties.SetHelpText(this, value ?? "");
        }
    }
}
