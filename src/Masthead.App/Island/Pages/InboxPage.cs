using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Masthead.App.Platform;
using Masthead.Core.Content;

namespace Masthead.App.Island.Pages;

/// <summary>Tıklanabilen üç (büyük menüde sekiz, yüksek kartta sığdığı kadar) satır; ötekiler "1/3" düğmesiyle sırayla gelir. Üstünde durulan satırın metni ayrıca açılır.</summary>
public sealed class InboxPage : Page
{
    /// <summary>İkinci menüye inerken geçilen satırlar onu değiştirmesin.</summary>
    private static readonly TimeSpan PeekDelay = TimeSpan.FromMilliseconds(180);

    private const double HeadHeight = 26, RowHeight = 24;

    private readonly Head _head;
    private readonly ActionButton _more;
    private readonly List<ActionButton> _actions = [];
    private readonly List<(Button Root, IconBox Icon, TextBlock Label, TextBlock Note, TextBlock Text)> _rows = [];
    private readonly DispatcherTimer _peek = new() { Interval = PeekDelay };
    private IReadOnlyList<IslandRow> _all = [];
    private readonly int _lines;
    /// <summary>Büyük menüde metni yanda duran satır.</summary>
    private string? _open;
    private bool _asked;
    private int _group;
    private Button? _hovered;
    /// <summary>Dosyalı satırda farenin basıldığı yer; biraz oynayınca sürükleme başlar.</summary>
    private Point? _pressed;

    public InboxPage(ContentEntry entry, ContentView view, IslandInput input) : base(entry, view, input)
    {
        _lines = double.IsNaN(view.Theme.PageHeight) ? ContentRules.MaxRows : Math.Max(3, (int)((view.Theme.PageHeight - HeadHeight) / RowHeight));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        _more = new ActionButton(view, "IslandButton", showLabel: true, _ => Next());
        buttons.Children.Add(_more);
        foreach (var _ in entry.Content.Actions ?? [])
        {
            var button = new ActionButton(view, "IslandButton", showLabel: true, id => input.Action(Key, id)) { Margin = new Thickness(6, 0, 0, 0) };
            _actions.Add(button);
            buttons.Children.Add(button);
        }
        // Yanında ayrıntı duran dar listede düğmeler alttadır ki başlık kesilmesin.
        bool below = view.Theme.Wide && view.Theme.PageWidth <= WidePage.ListWidth;
        Top(_head = new Head(view, below ? null : buttons), 4);
        if (below)
        {
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.VerticalAlignment = VerticalAlignment.Bottom;
            buttons.Margin = new Thickness(0, 6, 0, 0);
            DockPanel.SetDock(buttons, Dock.Bottom);
            Body.Children.Add(buttons);
        }

        var list = new StackPanel { Margin = new Thickness(-6, 0, -6, 0) };
        for (int i = 0; i < _lines; i++)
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

    /// <summary>Büyük menüde yan taraf boş kalmasın diye ilk bildirim kendiliğinden açılır.</summary>
    public void PeekFirst()
    {
        if (_asked || _all.Count == 0)
            return;
        _asked = true;
        if (_all.FirstOrDefault(r => r.Peek is not null)?.Peek is { } peek)
            Input.Action(Key, peek);
    }

    /// <summary>Yan tarafta bu satır açıldı; boşalırsa ilk bildirim yeniden açılabilir.</summary>
    public void Peeked(string? row)
    {
        _asked = false;
        if (row == _open)
            return;
        _open = row;
        WriteRows();
    }

    private Button CreateRow(ContentView view)
    {
        var line = new DockPanel();
        var icon = new IconBox(view, 15) { Margin = new Thickness(0, 0, 8, 0) };
        var text = view.Text(11, ContentView.Secondary, FontWeights.Normal);
        DockPanel.SetDock(text, Dock.Right);
        var label = view.Text(12.5, Brushes.White, FontWeights.SemiBold);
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
        root.PreviewMouseLeftButtonDown += (_, e) => _pressed = root.Tag is IslandRow { Files: not null } ? e.GetPosition(root) : null;
        root.PreviewMouseLeftButtonUp += (_, _) => _pressed = null;
        root.PreviewMouseMove += (_, e) =>
        {
            if (_pressed is not { } from || e.LeftButton != MouseButtonState.Pressed || root.Tag is not IslandRow { Files: { } files })
                return;
            var moved = e.GetPosition(root) - from;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;
            _pressed = null;
            _peek.Stop();
            root.ReleaseMouseCapture();
            FileDrops.DragOut(root, files);
        };
        _rows.Add((root, icon, label, note, text));
        return root;
    }

    private void Next()
    {
        _group = (_group + 1) * _lines >= _all.Count ? 0 : _group + 1;
        WriteRows();
    }

    protected override void Write(ContentEntry entry)
    {
        var c = entry.Content;
        _head.Set(c);
        for (int i = 0; i < _actions.Count; i++)
            _actions[i].Set(c.Actions![i]);
        _all = c.Rows ?? [];
        if (_group * _lines >= _all.Count)
            _group = 0;
        _more.Visibility = _all.Count > _lines ? Visibility.Visible : Visibility.Collapsed;
        WriteRows();
    }

    private void WriteRows()
    {
        _more.Set(new IslandAction("more", $"{_group + 1}/{Math.Max(1, (_all.Count + _lines - 1) / _lines)}"));
        // Son grup da tamamlanır.
        int first = Math.Max(0, Math.Min(_group * _lines, _all.Count - _lines));
        for (int i = 0; i < _lines; i++)
        {
            var (root, icon, label, note, text) = _rows[i];
            var row = first + i < _all.Count ? _all[first + i] : null;
            root.Tag = row;
            root.Visibility = row is null ? Visibility.Collapsed : Visibility.Visible;
            if (row is null)
                continue;
            if (View.Theme.Wide && row.Id == _open)
                root.Background = ContentView.Tile;
            else
                root.ClearValue(Control.BackgroundProperty);
            icon.Set(row.Icon, ContentView.Secondary);
            ContentView.SetText(label, row.Label);
            label.Foreground = row.Done ? ContentView.Secondary : Brushes.White;
            label.TextDecorations = row.Done ? TextDecorations.Strikethrough : null;
            label.MaxWidth = row.Note is null ? View.Theme.PageWidth : View.Theme.Wide ? 130 : 110;
            ContentView.SetText(note, row.Note ?? "");
            ContentView.SetText(text, row.Text);
            System.Windows.Automation.AutomationProperties.SetName(root, row.Label);
        }
    }
}
