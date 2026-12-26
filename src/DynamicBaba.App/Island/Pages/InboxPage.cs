using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicBaba.Core.Content;

namespace DynamicBaba.App.Island.Pages;

/// <summary>Tıklanabilen üç satır; ötekiler "+N" ile sırayla gelir. Üstünde durulan satır ikinci menüde açılır.</summary>
public sealed class InboxPage : Page
{
    private const int Lines = 3;
    /// <summary>İkinci menüye inerken geçilen satırlar onu değiştirmesin.</summary>
    private static readonly TimeSpan PeekDelay = TimeSpan.FromMilliseconds(180);

    private readonly Head _head;
    private readonly ActionButton _more;
    private readonly List<ActionButton> _actions = [];
    private readonly List<(Button Root, IconBox Icon, TextBlock Label, TextBlock Note, TextBlock Text)> _rows = [];
    private readonly DispatcherTimer _peek = new() { Interval = PeekDelay };
    private IReadOnlyList<IslandRow> _all = [];
    private int _group;
    private Button? _hovered;

    public InboxPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(_more = new ActionButton(view, "IslandButton", showLabel: true, _ => Next()));
        foreach (var _ in entry.Content.Actions ?? [])
        {
            var button = new ActionButton(view, "IslandButton", showLabel: true, id => input.Action(Key, id)) { Margin = new Thickness(6, 0, 0, 0) };
            _actions.Add(button);
            buttons.Children.Add(button);
        }
        Top(_head = new Head(view, buttons), 4);

        var list = new StackPanel { Margin = new Thickness(-6, 0, -6, 0) };
        for (int i = 0; i < Lines; i++)
            list.Children.Add(CreateRow(view));
        Body.Children.Add(list);
        _peek.Tick += (_, _) =>
        {
            _peek.Stop();
            if (Keyboard.FocusedElement is not TextBox && _hovered?.Tag is IslandRow { Peek: { } peek })
                Input.Action(Key, peek);
        };
        Root.Unloaded += (_, _) => _peek.Stop();
    }

    private Button CreateRow(ContentView view)
    {
        var line = new DockPanel();
        var icon = new IconBox(view, 15) { Margin = new Thickness(0, 0, 8, 0) };
        var text = view.Text(11, ContentView.Secondary, FontWeights.Normal);
        DockPanel.SetDock(text, Dock.Right);
        var label = view.Text(12.5, Brushes.White, FontWeights.SemiBold);
        label.MaxWidth = 110;
        var note = view.Text(12, ContentView.Secondary, FontWeights.Normal);
        note.Margin = new Thickness(7, 0, 8, 0);
        line.Children.Add(icon);
        line.Children.Add(text);
        line.Children.Add(label);
        line.Children.Add(note);
        var root = new Button { Style = (Style)Application.Current.FindResource("IslandRowButton"), Content = line };
        root.Click += (_, _) =>
        {
            if (root.Tag is IslandRow { Action: { } action })
                Input.Action(Key, action);
        };
        root.MouseEnter += (_, _) =>
        {
            _hovered = root;
            _peek.Stop();
            _peek.Start();
        };
        root.MouseLeave += (_, _) => _peek.Stop();
        _rows.Add((root, icon, label, note, text));
        return root;
    }

    private void Next()
    {
        _group = (_group + 1) * Lines >= _all.Count ? 0 : _group + 1;
        WriteRows();
    }

    protected override void Write(ContentEntry entry)
    {
        var c = entry.Content;
        _head.Set(c);
        for (int i = 0; i < _actions.Count; i++)
            _actions[i].Set(c.Actions![i]);
        _all = c.Rows ?? [];
        if (_group * Lines >= _all.Count)
            _group = 0;
        _more.Visibility = _all.Count > Lines ? Visibility.Visible : Visibility.Collapsed;
        _more.Set(new IslandAction("more", $"+{Math.Max(1, _all.Count - Lines)}"));
        WriteRows();
    }

    private void WriteRows()
    {
        // Son grup da üçe tamamlanır.
        int first = Math.Max(0, Math.Min(_group * Lines, _all.Count - Lines));
        for (int i = 0; i < Lines; i++)
        {
            var (root, icon, label, note, text) = _rows[i];
            var row = first + i < _all.Count ? _all[first + i] : null;
            root.Tag = row;
            root.Visibility = row is null ? Visibility.Collapsed : Visibility.Visible;
            if (row is null)
                continue;
            icon.Set(row.Icon, ContentView.Secondary);
            ContentView.SetText(label, row.Label);
            ContentView.SetText(note, row.Note ?? "");
            ContentView.SetText(text, row.Text);
            System.Windows.Automation.AutomationProperties.SetName(root, row.Label);
        }
    }
}
