using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island;

/// <summary>
/// Bir içeriğin başlık, süre, kaydırıcı ve butonları. Aynı biçimdeki yeni içerik öğeleri yeniden
/// kurmadan, yalnızca değişen değerleri yazarak gösterilir.
/// </summary>
public sealed class ContentRow : StackPanel
{
    /// <summary>Hangi öğelerin bulunduğu; değişirse satır baştan kurulur.</summary>
    private sealed record Shape(bool Icon, bool Text, bool Progress, (bool Countdown, bool CanSeek)? Timeline, string Sliders, string Actions, string Rows)
    {
        public static Shape Of(IslandContent c, bool interactive) => new(c.Icon is not null, c.Text is not null,
            c.Progress is not null && c.Timeline is null,
            c.Timeline is { } t ? (t.Countdown, t.CanSeek) : null,
            interactive && c.Sliders is { } s ? string.Join('\n', s.Select(x => $"{x.Id}\t{x.Action?.Id}")) : "",
            interactive && c.Actions is { } a ? string.Join('\n', a.Select(x => x.Id)) : "",
            c.Rows is { } r ? string.Join('\n', r.Select(x => $"{x.Id}\t{x.Value is not null}")) : "");
    }

    private readonly ContentKey _key;
    private readonly ContentView _view;
    private readonly IslandInput? _input;
    private readonly Shape _shape;
    private readonly IconBox? _icon;
    private readonly TextBlock _title;
    private readonly TextBlock? _text;
    private readonly DragBar? _progress;
    private readonly LiveTimeline? _timeline;
    private readonly List<(TextBlock Label, DragBar Bar, ActionButton? Button)> _sliders = [];
    private readonly List<ActionButton> _actions = [];
    private readonly List<(TextBlock Label, TextBlock Text, DragBar? Bar)> _rows = [];

    /// <param name="input">Verilmezse yalnızca gösterir.</param>
    public ContentRow(ContentEntry entry, ContentView view, IslandInput? input)
    {
        var content = entry.Content;
        _key = entry.Key;
        _view = view;
        _input = input;
        _shape = Shape.Of(content, input is not null);

        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(_title = view.Text(14, Brushes.White, FontWeights.SemiBold));
        if (_shape.Text)
            lines.Children.Add(_text = view.Text(12, ContentView.Secondary, FontWeights.Normal));
        var top = new DockPanel { Background = Brushes.Transparent }; // Boş yeri de tutulabilsin.
        Header = top;
        if (_shape.Icon)
        {
            _icon = new IconBox(view, 20) { Margin = new Thickness(0, 0, 14, 0) };
            top.Children.Add(_icon);
        }
        top.Children.Add(lines);
        Children.Add(top);

        if (content.Timeline is { } timeline)
            Children.Add(BuildTimeline(timeline, entry.ReceivedAt, out _timeline));
        else if (_shape.Progress)
            Children.Add(_progress = new DragBar("İlerleme") { Margin = new Thickness(0, 4, 0, 0) });
        if (_shape.Rows.Length > 0)
            Children.Add(BuildRows(content.Rows!));
        if (_shape.Sliders.Length > 0)
            Children.Add(BuildSliders(content.Sliders!));
        if (_shape.Actions.Length > 0)
        {
            var panel = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var action in content.Actions!)
            {
                var button = new ActionButton(view, "IslandButton", showLabel: true, id => input!.Action(_key, id))
                {
                    Margin = new Thickness(0, 4, 8, 0),
                };
                _actions.Add(button);
                panel.Children.Add(button);
            }
            Children.Add(panel);
        }
        Write(entry);
    }

    /// <summary>İkon ve başlık; sayfa buradan tutulup taşınır.</summary>
    public FrameworkElement Header { get; }

    /// <param name="resized">Yazı genişliği değişti; satır başka yükseklik isteyebilir.</param>
    /// <returns>Biçim değiştiyse <c>false</c>: yeni satır kurulmalı.</returns>
    public bool TryUpdate(ContentEntry entry, out bool resized)
    {
        resized = false;
        if (entry.Key != _key || Shape.Of(entry.Content, _input is not null) != _shape)
            return false;
        resized = Write(entry);
        _timeline?.Set(entry.Content.Timeline!, entry.ReceivedAt);
        return true;
    }

    private bool Write(ContentEntry entry)
    {
        var content = entry.Content;
        ContentView.SetText(_title, content.Title);
        if (_text is not null)
            ContentView.SetText(_text, content.Text!);
        _icon?.Set(content.Icon, Brushes.White);
        if (_progress is not null)
            _progress.Value = content.Progress!.Value;
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = content.Rows![i];
            var (label, text, bar) = _rows[i];
            ContentView.SetText(label, row.Label);
            ContentView.SetText(text, row.Text);
            if (bar is not null)
                bar.Value = row.Value!.Value;
        }
        for (int i = 0; i < _sliders.Count; i++)
        {
            var slider = content.Sliders![i];
            var (label, bar, button) = _sliders[i];
            ContentView.SetText(label, slider.Label);
            AutomationProperties.SetName(bar, slider.Label);
            bar.Value = slider.Value;
            button?.Set(slider.Action!);
        }
        bool resized = false;
        for (int i = 0; i < _actions.Count; i++)
            resized |= _actions[i].Set(content.Actions![i]);
        return resized;
    }

    private DockPanel BuildTimeline(IslandTimeline timeline, long receivedAt, out LiveTimeline live)
    {
        var bar = new DragBar("Süre", timeline.CanSeek ? _input : null, new ControlRef(_key)) { Margin = new Thickness(8, 0, 8, 0) };
        var label = _view.Text(11, ContentView.Secondary, FontWeights.Normal);
        var panel = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        panel.Children.Add(label);
        TextBlock? total = null;
        if (!timeline.Countdown)
        {
            total = _view.Text(11, ContentView.Secondary, FontWeights.Normal);
            DockPanel.SetDock(total, Dock.Right);
            panel.Children.Add(total);
        }
        panel.Children.Add(bar);

        var current = timeline;
        TimeSpan? measured = null;
        live = new LiveTimeline(panel, timeline, receivedAt, (next, position) =>
        {
            current = next;
            if (measured != next.Duration)
            {
                // En uzun yazıya göre yer ayrılır; rakam sayısı değişince çubuk kaymaz.
                measured = next.Duration;
                string longest = IslandTimeline.Format(next.Duration);
                label.MinWidth = Math.Ceiling(_view.Measure(longest, 11));
                if (total is not null)
                    ContentView.SetText(total, longest);
            }
            if (bar.IsDragging)
                return;
            bar.Value = next.FractionAt(position);
            ContentView.SetText(label, next.Label(position));
        });
        bar.Dragged += value => ContentView.SetText(label, current.Label(current.Duration * value));
        return panel;
    }

    private StackPanel BuildRows(IReadOnlyList<IslandRow> rows)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var row in rows)
        {
            var label = _view.Text(12, ContentView.Secondary, FontWeights.Normal);
            label.Width = 104;
            var text = _view.Text(12, Brushes.White, FontWeights.Normal);
            text.HorizontalAlignment = HorizontalAlignment.Right;
            text.TextAlignment = TextAlignment.Right;
            var line = new DockPanel { Height = 22 };
            line.Children.Add(label);
            DragBar? bar = null;
            if (row.Value is not null)
            {
                bar = new DragBar(row.Label);
                // Sabit genişlik: çubuklar alt alta aynı yerde bitsin.
                text.Width = 44;
                DockPanel.SetDock(text, Dock.Right);
                line.Children.Add(text);
                line.Children.Add(bar);
            }
            else
            {
                line.Children.Add(text);
            }
            stack.Children.Add(line);
            _rows.Add((label, text, bar));
        }
        return stack;
    }

    private StackPanel BuildSliders(IReadOnlyList<IslandSlider> sliders)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        bool anyButton = sliders.Any(s => s.Action is not null);
        foreach (var slider in sliders)
        {
            var label = _view.Text(12, ContentView.Secondary, FontWeights.Normal);
            label.Width = 88;
            var row = new DockPanel { Height = 22 };
            row.Children.Add(label);
            ActionButton? button = null;
            if (slider.Action is not null)
            {
                button = new ActionButton(_view, "IslandIconButton", showLabel: false, id => _input!.Action(_key, id))
                {
                    Margin = new Thickness(8, 0, 0, 0),
                };
                DockPanel.SetDock(button, Dock.Right);
                row.Children.Add(button);
            }
            var bar = new DragBar(slider.Label, _input, new ControlRef(_key, slider.Id));
            // Düğmesi olmayan satırın çubuğu da ötekilerle aynı hizada bitsin.
            if (anyButton && button is null)
                bar.Margin = new Thickness(0, 0, 34, 0);
            row.Children.Add(bar);
            stack.Children.Add(row);
            _sliders.Add((label, bar, button));
        }
        return stack;
    }
}

/// <summary>İkon veya resim; yalnızca değişince yeniden çözülür.</summary>
public sealed class IconBox(ContentView view, double size) : Decorator
{
    private IslandIcon? _icon;
    private Brush? _ink;

    public void Set(IslandIcon? icon, Brush ink)
    {
        if (_ink == ink && _icon?.Glyph == icon?.Glyph && ReferenceEquals(_icon?.Png, icon?.Png))
            return;
        _icon = icon;
        _ink = ink;
        Child = view.Icon(icon, size, ink);
        Width = Height = size;
        Visibility = Child is null ? Visibility.Collapsed : Visibility.Visible;
    }
}

public sealed class ActionButton : Button
{
    private readonly IconBox _icon;
    private readonly TextBlock? _label;
    private IslandAction? _action;

    public ActionButton(ContentView view, string style, bool showLabel, Action<string> onClick)
    {
        Style = (Style)Application.Current.FindResource(style);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_icon = new IconBox(view, 12));
        if (showLabel)
            row.Children.Add(_label = view.Text(12, Brushes.White, FontWeights.Normal));
        Content = row;
        Click += (_, _) => onClick(_action!.Id);
    }

    /// <returns>Yazı veya ikonun varlığı değişti, genişlik değişebilir.</returns>
    public bool Set(IslandAction action)
    {
        if (_action == action)
            return false;
        bool resized = _action?.Label != action.Label || _action?.Icon is null != action.Icon is null;
        _action = action;
        var ink = action.Selected ? Brushes.Black : Brushes.White;
        _icon.Set(action.Icon, ink);
        if (_label is not null)
        {
            ContentView.SetText(_label, action.Label);
            _label.Foreground = ink;
            _label.Margin = new Thickness(action.Icon is null ? 0 : 6, 0, 0, 0);
        }
        if (action.Selected)
            Background = Brushes.White;
        else
            ClearValue(BackgroundProperty);
        // İçeriği panel olduğu için buton adını kendisi çıkaramaz.
        AutomationProperties.SetName(this, action.Label);
        AutomationProperties.SetItemStatus(this, action.Selected ? "Seçili" : "");
        return resized;
    }
}
