using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.App.Island.Pages;

/// <summary>Uygulama simgeleri; yer varsa altlarında adları yazar. Sığmayanlar büyük menüdeki sayfadadır.</summary>
public sealed class AppsPage : Page
{
    private const double Cell = 58, Roomy = 86, Tight = 48, CellHeight = 49, Bare = 44, Side = 30;

    private readonly List<(Button Root, IconBox Icon, TextBlock Label)> _apps = [];

    public AppsPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        double width = view.Theme.PageWidth, height = view.Theme.PageHeight;
        bool named = width >= 2 * Cell;
        int count = entry.Content.Rows!.Count;
        // Uygulama azken yer bol: adlar kesilmeden sığar.
        double cell = named ? Math.Clamp(width / Math.Clamp((int)(width / Cell), 1, count), Cell, Roomy) : Bare;
        int columns = Math.Max(1, (int)(width / cell + 0.01));
        int room = double.IsNaN(height) ? count : columns * Math.Max(1, (int)(height / CellHeight));
        bool more = count > room;
        // Tek başına alt satıra düşen simge kalmasın: ya biraz sıkışıp tek satır olur ya da satırlar eşitlenir.
        if (named && !more && count > columns)
            columns = count * Tight <= width ? count : (int)Math.Ceiling(count / Math.Ceiling((double)count / columns));
        double label = Math.Min(cell, width / columns) - 6;
        var grid = new UniformGrid { Columns = columns, VerticalAlignment = double.IsNaN(height) ? VerticalAlignment.Top : VerticalAlignment.Center };
        for (int i = 0; i < (more ? room - 1 : count); i++)
        {
            int index = i;
            var (root, icon, text) = Create(named, label, () => input.Action(Key, (string)_apps[index].Root.Tag));
            _apps.Add((root, icon, text));
            grid.Children.Add(root);
        }
        if (more)
        {
            var (root, icon, text) = Create(named, label, () => input.OpenMenu(Key));
            icon.Set(new("\uE712"), Brushes.White);
            text.Text = Texts.Get("apps.all");
            AutomationProperties.SetName(root, Texts.Get("apps.all"));
            grid.Children.Add(root);
        }
        Body.Children.Add(grid);
    }

    private (Button, IconBox, TextBlock) Create(bool named, double width, Action click)
    {
        var icon = new IconBox(View, Side, 8, 18) { HorizontalAlignment = HorizontalAlignment.Center };
        var label = View.Text(10, ContentView.Secondary, FontWeights.Normal);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.MaxWidth = width;
        label.Margin = new Thickness(0, 2, 0, 0);
        label.Visibility = named ? Visibility.Visible : Visibility.Collapsed;
        var root = new Button
        {
            Style = (Style)Application.Current.FindResource("IslandAppButton"),
            Height = CellHeight,
            Content = new StackPanel { Children = { icon, label } },
        };
        root.Click += (_, _) => click();
        return (root, icon, label);
    }

    protected override void Write(ContentEntry entry)
    {
        for (int i = 0; i < _apps.Count; i++)
        {
            var row = entry.Content.Rows![i];
            var (root, icon, label) = _apps[i];
            root.Tag = row.Action;
            root.ToolTip = null;
            icon.Set(row.Icon, Brushes.White);
            ContentView.SetText(label, row.Label);
            AutomationProperties.SetName(root, row.Label);
        }
    }
}
