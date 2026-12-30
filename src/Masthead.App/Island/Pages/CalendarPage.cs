using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Masthead.Core.Calendar;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.App.Island.Pages;

/// <summary>Küçük adada seçili günün haftası, büyük menüde ve yüksek kartta bütün ay; yanında (altında) o günün etkinlikleri.</summary>
public sealed class CalendarPage : Page
{
    private const int Week = 7;
    private const double MonthWidth = 214, MonthHeight = 200, TallHeight = 300;
    private readonly bool _wholeMonth;
    private static string[] DayNames => Texts.Get("date.days").Split(' ');

    private readonly List<(Button Button, TextBlock Label, Ellipse Dot)> _days = [];
    private readonly List<(FrameworkElement Root, TextBlock Time, TextBlock Title, TextBlock Place, ActionButton? Remove)> _events = [];
    private readonly TextBlock _dayTitle, _empty;
    private readonly TextBlock? _month;
    private readonly ActionButton? _today;

    /// <summary>Yalnızca büyük menüde; küçük sayfada yer yok.</summary>
    public ReplyBox? Reply { get; }

    public CalendarPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        bool wide = view.Theme.Wide;
        _wholeMonth = wide || view.Theme.PageHeight >= MonthHeight;
        var names = new UniformGrid { Columns = Week };
        var days = new UniformGrid { Columns = Week };
        foreach (string name in DayNames)
        {
            var label = view.Text(10, ContentView.Secondary, FontWeights.Normal, name);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            names.Children.Add(label);
        }
        for (int i = 0; i < (_wholeMonth ? CalendarContent.GridDays : Week); i++)
            days.Children.Add(CreateDay());
        var grid = new StackPanel { Children = { names, days } };

        _dayTitle = view.Text(wide ? 13 : 11, wide ? Brushes.White : ContentView.Secondary, wide ? FontWeights.SemiBold : FontWeights.Normal);
        _empty = view.Text(12, ContentView.Secondary, FontWeights.Normal);
        _empty.TextWrapping = TextWrapping.Wrap;
        _empty.Margin = new Thickness(0, 2, 0, 0);
        var list = new StackPanel { Children = { _dayTitle, _empty } };
        for (int i = 0; i < (wide ? ContentRules.MaxRows : !_wholeMonth ? 2 : 5); i++)
            list.Children.Add(CreateEvent(wide));

        if (!wide)
        {
            Top(grid, 2);
            // İki satırlık karta yalnızca ay sığar; etkinlik olan günler noktayla görünür.
            if (!_wholeMonth || view.Theme.PageHeight > TallHeight)
                Body.Children.Add(list);
            return;
        }
        _month = view.Text(13, Brushes.White, FontWeights.SemiBold);
        _today = Tool(new(CalendarContent.TodayAction, Texts.Get("date.today")), label: true);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Children = { _today,
            Tool(new(CalendarContent.PreviousAction, Texts.Get("calendar.previous"), new("\uE76B"))), Tool(new(CalendarContent.NextAction, Texts.Get("calendar.next"), new("\uE76C"))) } };
        DockPanel.SetDock(tools, Dock.Right);
        var month = new StackPanel { Width = MonthWidth, Children = { new DockPanel { Height = 28, Margin = new Thickness(6, 0, 0, 4), Children = { tools, _month } }, grid } };
        DockPanel.SetDock(month, Dock.Left);
        _dayTitle.Margin = new Thickness(0, 6, 0, 6);
        Body.Children.Add(month);
        if (entry.Content.Reply is { } reply)
        {
            var box = Reply = new ReplyBox(view, input, Key, reply, showSend: false);
            var send = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = { Send(Texts.Get("calendar.addHere"), null), Send(Texts.Get("calendar.addGoogle"), CalendarContent.GoogleReply) } };
            var add = new StackPanel { Margin = new Thickness(18, 8, 4, 2), Children = { box, send } };
            DockPanel.SetDock(add, Dock.Bottom);
            Body.Children.Add(add);

            ActionButton Send(string name, string? id)
            {
                var button = new ActionButton(view, "IslandButton", showLabel: true, _ => box.Send(id)) { Margin = new Thickness(0, 0, 6, 0) };
                button.Set(new("add", name));
                return button;
            }
        }
        list.Margin = new Thickness(18, 0, 4, 0);
        Body.Children.Add(list);

        ActionButton Tool(IslandAction action, bool label = false)
        {
            var button = new ActionButton(view, label ? "IslandButton" : "IslandRoundButton", label, id => input.Action(Key, id), 10) { VerticalAlignment = VerticalAlignment.Center };
            button.Set(action);
            return button;
        }
    }

    private Button CreateDay()
    {
        var label = View.Text(12, Brushes.White, FontWeights.Normal);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        var dot = new Ellipse { Width = 3, Height = 3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) };
        var button = new Button
        {
            Style = (Style)Application.Current.FindResource("IslandRoundButton"),
            Width = 25,
            Height = 25,
            Margin = new Thickness(0, 1, 0, 1),
            Content = new Grid { Width = 25, Height = 25, Children = { label, dot } },
        };
        button.Click += (_, _) => Input.Action(Key, (string)button.Tag);
        _days.Add((button, label, dot));
        return button;
    }

    private DockPanel CreateEvent(bool wide)
    {
        var time = View.Text(11.5, ContentView.Secondary, FontWeights.Normal);
        time.Width = 78;
        var title = View.Text(12.5, Brushes.White, FontWeights.SemiBold);
        var place = View.Text(11.5, ContentView.Secondary, FontWeights.Normal);
        place.Margin = new Thickness(7, 0, 0, 0);
        title.MaxWidth = wide ? 160 : 150;
        ActionButton? remove = wide ? new ActionButton(View, "IslandSmallButton", showLabel: false, id => Input.Action(Key, id), 9) : null;
        var root = new DockPanel { Height = wide ? 23 : 18 };
        if (remove is not null)
        {
            DockPanel.SetDock(remove, Dock.Right);
            root.Children.Add(remove);
        }
        foreach (var text in new[] { time, title, place })
            root.Children.Add(text);
        _events.Add((root, time, title, place, remove));
        return root;
    }

    protected override void Write(ContentEntry entry)
    {
        var c = entry.Content.Calendar!;
        int first = _wholeMonth ? 0 : Math.Max(0, c.Days.ToList().FindIndex(d => d.Selected)) / Week * Week;
        for (int i = 0; i < _days.Count; i++)
        {
            var day = c.Days[first + i];
            var (button, label, dot) = _days[i];
            button.Tag = day.Id;
            ContentView.SetText(label, day.Label);
            label.Foreground = day.Selected ? Brushes.Black : day.Today ? View.Accent : Brushes.White;
            label.FontWeight = day.Selected || day.Today ? FontWeights.Bold : FontWeights.Normal;
            label.Opacity = day.Outside && !day.Selected ? 0.35 : 1;
            dot.Fill = day.Selected ? Brushes.Black : View.Accent;
            dot.Visibility = day.Marked ? Visibility.Visible : Visibility.Collapsed;
            if (day.Selected)
                button.Background = View.Accent;
            else
                button.ClearValue(Control.BackgroundProperty);
            AutomationProperties.SetName(button, day.Name);
            AutomationProperties.SetItemStatus(button, day.Selected ? Texts.Get("name.selected") : "");
        }
        if (_month is not null)
            ContentView.SetText(_month, c.Month);
        if (_today is not null)
            _today.Visibility = c.IsCurrent ? Visibility.Collapsed : Visibility.Visible;

        int hidden = c.Events.Count - _events.Count;
        ContentView.SetText(_dayTitle, hidden > 0 ? $"{c.DayTitle} · {Texts.Count("calendar.more", hidden)}" : c.DayTitle);
        ContentView.SetText(_empty, c.Empty);
        _empty.Visibility = c.Events.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < _events.Count; i++)
        {
            var (root, time, title, place, remove) = _events[i];
            root.Visibility = i < c.Events.Count ? Visibility.Visible : Visibility.Collapsed;
            if (i >= c.Events.Count)
                continue;
            ContentView.SetText(time, c.Events[i].Text);
            ContentView.SetText(title, c.Events[i].Label);
            ContentView.SetText(place, c.Events[i].Note ?? "");
            if (remove is null)
                continue;
            remove.Visibility = c.Events[i].Action is null ? Visibility.Collapsed : Visibility.Visible;
            if (c.Events[i].Action is { } action)
                remove.Set(new(action, Texts.Format("calendar.delete", ("name", c.Events[i].Label)), new("\uE711")));
        }
    }
}
