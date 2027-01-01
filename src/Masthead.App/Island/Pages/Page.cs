using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.Core.Content;

namespace Masthead.App.Island.Pages;

/// <summary>
/// Açık panelin sabit boylu bir sayfası. Aynı biçimdeki yeni içerik öğeleri yeniden kurmadan,
/// yalnızca değişen değerleri yazarak gösterilir.
/// </summary>
public abstract class Page
{
    private readonly string _shape;

    protected Page(ContentEntry entry, ContentView view, IslandInput input)
    {
        Key = entry.Key;
        View = view;
        Input = input;
        _shape = ShapeOf(entry.Content);
        Root = ContentView.Root(Body, default);
        Root.Width = view.Theme.PageWidth;
        Root.Height = view.Theme.PageHeight;
    }

    public ContentKey Key { get; }

    public Border Root { get; }

    protected ContentView View { get; }

    protected IslandInput Input { get; }

    protected DockPanel Body { get; } = new() { LastChildFill = true };

    /// <returns>Biçim değiştiyse <c>false</c>: yeni sayfa kurulmalı.</returns>
    public bool TryUpdate(ContentEntry entry)
    {
        if (entry.Key != Key || ShapeOf(entry.Content) != _shape)
            return false;
        Write(entry);
        return true;
    }

    protected abstract void Write(ContentEntry entry);

    /// <summary>İçerikte ne varsa onu gösterebilen düzeni seçer.</summary>
    public static Page Create(ContentEntry entry, ContentView view, IslandInput input)
    {
        var c = entry.Content;
        Page page = c.Layout switch
        {
            IslandLayout.Media => new MediaPage(entry, view, input),
            IslandLayout.Summary => new SummaryPage(entry, view, input),
            IslandLayout.Inbox when c.Rows is not null => new InboxPage(entry, view, input),
            IslandLayout.Apps when c.Rows is not null => new AppsPage(entry, view, input),
            IslandLayout.Detail => new DetailPage(entry, view, input),
            IslandLayout.Choices when c.Actions is not null => new ChoicesPage(entry, view, input),
            IslandLayout.Calendar when c.Calendar is not null => new CalendarPage(entry, view, input),
            IslandLayout.Weather when c.Weather is not null => new WeatherPage(entry, view, input),
            IslandLayout.Controls when c.Actions is not null => new ControlsPage(entry, view, input),
            _ when c.Sliders is not null => new LevelsPage(entry, view, input),
            _ when c.Rows is not null && view.Theme.Wide => new CardsPage(entry, view, input),
            _ when c.Rows is not null => new ListPage(entry, view, input),
            _ when c.Timeline is { Countdown: true } or { Endless: true } => new TimerPage(entry, view, input),
            _ => new PlainPage(entry, view, input),
        };
        page.Write(entry);
        return page;
    }

    private static string ShapeOf(IslandContent c) => string.Join('\n',
        [$"{c.Layout} {c.Layout == IslandLayout.Inbox && c.Rows is null} {c.Reply?.Id} {c.Title.Length == 0} {c.Text is null} {c.LongText is null} {c.Icon is null} {c.Progress is null} {c.Timeline?.Countdown} {c.Timeline?.CanSeek} {c.Timeline?.Endless} {c.Weather is null} {c.Calendar is null} {c.Layout == IslandLayout.Detail && c.Icon?.Png is null}",
            .. (c.Sliders ?? []).Select(s => $"s{s.Id}\t{s.Action?.Id}"),
            .. (c.Actions ?? []).Select(a => $"a{a.Id}\t{a.Icon is null}\t{(c.Layout is IslandLayout.Detail or IslandLayout.Auto && !a.IconOnly ? a.Label : "")}"),
            .. (c.Layout == IslandLayout.Inbox ? [] : c.Rows ?? []).Select(r => $"r{r.Id}\t{r.Value is null}")]);

    protected void Top(FrameworkElement element, double bottom = 0)
    {
        element.Margin = new Thickness(0, 0, 0, bottom);
        DockPanel.SetDock(element, Dock.Top);
        Body.Children.Add(element);
    }

    /// <summary>Sayfanın adı ve yanında soluk açıklaması.</summary>
    protected sealed class Head : DockPanel
    {
        private readonly TextBlock _title, _text;

        public Head(ContentView view, UIElement? right = null)
        {
            Height = 22;
            if (right is not null)
            {
                SetDock(right, Dock.Right);
                Children.Add(right);
            }
            _title = view.Text(13, Brushes.White, FontWeights.SemiBold);
            _text = view.Text(11.5, ContentView.Secondary, FontWeights.Normal);
            _text.Margin = new Thickness(7, 1, 0, 0);
            Children.Add(_title);
            Children.Add(_text);
        }

        public void Set(IslandContent content)
        {
            ContentView.SetText(_title, content.Title);
            ContentView.SetText(_text, content.Text ?? "");
        }
    }
}
