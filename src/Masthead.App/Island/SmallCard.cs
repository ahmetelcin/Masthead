using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.App.Modules;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.App.Island;

/// <summary>Ana ekrandaki en dar kart: simge, tek değer ve adı. Tıklanınca sayfası açılır.</summary>
public sealed class SmallCard
{
    private readonly IconBox _icon;
    private readonly TextBlock _value, _name;
    private readonly LiveTimeline? _clock;

    public SmallCard(ContentEntry entry, ContentView view, IslandInput input)
    {
        Key = entry.Key;
        double width = view.Theme.PageWidth;
        _icon = new IconBox(view, 26, 7, 17) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 9) };
        _value = view.Text(18, Brushes.White, FontWeights.SemiBold);
        _name = view.Text(11, ContentView.Secondary, FontWeights.Normal);
        _value.MaxWidth = _name.MaxWidth = width;
        Root = new Button
        {
            Style = (Style)Application.Current.FindResource("IslandAppButton"),
            Width = width,
            Height = view.Theme.PageHeight,
            Content = new StackPanel { Width = width, Children = { _icon, _value, _name } },
        };
        Root.Click += (_, _) => input.OpenMenu(Key);
        if (Clock(entry.Content) is { } clock)
            _clock = new LiveTimeline(_value, clock, entry.ReceivedAt, (time, position) => ContentView.SetText(_value, time.Label(position)));
        TryUpdate(entry);
    }

    public ContentKey Key { get; }

    public Button Root { get; }

    private static IslandTimeline? Clock(IslandContent c) => c.Layout != IslandLayout.Media && c.Timeline is { } t && (t.Countdown || t.Endless) ? t : null;

    /// <returns><c>false</c>: sayaç başladı veya bitti, kart yeniden kurulmalı.</returns>
    public bool TryUpdate(ContentEntry entry)
    {
        var c = entry.Content;
        var clock = Clock(c);
        if (clock is null != _clock is null)
            return false;
        string page = PageList.Describe(entry).Name;
        _icon.Set(c.Layout == IslandLayout.Media ? c.Icon : new(PageList.Describe(entry).Glyph), Brushes.White);
        if (clock is not null)
        {
            _clock!.Set(clock, entry.ReceivedAt);
            ContentView.SetText(_name, c.Title);
            AutomationProperties.SetName(Root, c.Title);
            return true;
        }
        var (value, name) = c switch
        {
            { Layout: IslandLayout.Media or IslandLayout.Summary or IslandLayout.Weather } => (c.Title, c.Text ?? page),
            { Sliders: [var first, ..] } => (Phrases.Percent((int)Math.Round(first.Value * 100)), page),
            { Progress: { } progress } => (Phrases.Percent((int)Math.Round(progress * 100)), page),
            { Calendar: { } calendar } => (calendar.Days.FirstOrDefault(d => d.Today)?.Label ?? "", calendar.Month),
            { Layout: IslandLayout.Inbox } => ($"{c.Rows?.Count ?? 0}", page),
            { Rows: [var row, ..] } when row.Text.Length > 0 => (row.Text, row.Label),
            _ => (c.Title, c.Text ?? page),
        };
        ContentView.SetText(_value, value);
        ContentView.SetText(_name, name);
        AutomationProperties.SetName(Root, $"{page}: {value}");
        return true;
    }
}
