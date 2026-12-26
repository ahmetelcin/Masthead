using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Solda büyük başlık (saat), sağda bütün modüllerin kısa bilgileri.</summary>
public sealed class SummaryPage : Page
{
    private const int MaxFacts = 5;
    private const double WideFacts = 190;

    private readonly TextBlock _title, _text;
    private readonly List<(IconBox Icon, TextBlock? Label, TextBlock Text)> _facts = [];

    public SummaryPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        bool wide = view.Theme.Wide;
        var facts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var _ in (entry.Content.Rows ?? []).Take(wide ? ContentRules.MaxRows : MaxFacts))
        {
            var icon = new IconBox(view, 13) { Margin = new Thickness(0, 0, 8, 0) };
            var text = view.Text(12, Brushes.White, FontWeights.Normal);
            TextBlock? label = null;
            if (wide)
            {
                // Yer varken değerin ne olduğu da yazar.
                label = view.Text(12.5, ContentView.Secondary, FontWeights.Normal);
                text.FontWeight = FontWeights.SemiBold;
                DockPanel.SetDock(text, Dock.Right);
                facts.Children.Add(new DockPanel { Width = WideFacts, Height = 23, Children = { icon, text, label } });
            }
            else
            {
                facts.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Height = 19, Children = { icon, text } });
            }
            _facts.Add((icon, label, text));
        }
        DockPanel.SetDock(facts, Dock.Right);
        Body.Children.Add(facts);

        _title = view.Text(wide ? 60 : 42, Brushes.White, FontWeights.SemiBold);
        _title.FontFamily = ContentView.DisplayFont;
        _title.LineHeight = wide ? 64 : 46;
        _title.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        _text = view.Text(12.5, ContentView.Secondary, FontWeights.Normal);
        Body.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _text } });
    }

    protected override void Write(ContentEntry entry)
    {
        ContentView.SetText(_title, entry.Content.Title);
        ContentView.SetText(_text, entry.Content.Text ?? "");
        for (int i = 0; i < _facts.Count; i++)
        {
            var row = entry.Content.Rows![i];
            _facts[i].Icon.Set(row.Icon, ContentView.Secondary);
            ContentView.SetText(_facts[i].Text, row.Text);
            if (_facts[i].Label is { } label)
                ContentView.SetText(label, row.Label);
        }
    }
}
