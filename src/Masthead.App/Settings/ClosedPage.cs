using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Masthead.App.Island;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.App.Settings;

/// <summary>Kapalı adanın bölümleri: önce hapta bölüme, sonra altında ne duracağına basılır.</summary>
internal sealed class ClosedPage : StackPanel
{
    private static readonly string[] Places = [Texts.Get("closed.left"), Texts.Get("closed.center"), Texts.Get("closed.right")];

    private readonly IslandStateMachine _state;
    private readonly ContentView _view;
    private readonly RadioButton[] _slots = [new(), new(), new()];
    private readonly ContentControl _choices = new() { Focusable = false };
    private readonly TextBlock _heading = SettingsParts.Heading("");
    private bool _music;
    private int _place;

    public ClosedPage(IslandStateMachine state, ContentView view, Brush tint)
    {
        (_state, _view) = (state, view);
        var row = new UniformGrid { Rows = 1 };
        for (int i = 0; i < _slots.Length; i++)
        {
            int place = i;
            _slots[i].SetResourceReference(StyleProperty, "Slot");
            _slots[i].IsChecked = i == _place;
            _slots[i].Checked += (_, _) =>
            {
                _place = place;
                ShowChoices();
            };
            row.Children.Add(_slots[i]);
        }
        var pill = new Border
        {
            Child = row,
            Width = 440,
            Height = 58,
            CornerRadius = new CornerRadius(29),
            Background = tint,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(3),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var reset = new Button { Content = Texts.Get("closed.reset"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        reset.SetResourceReference(StyleProperty, "PlainButton");
        reset.Click += (_, _) => _state.SetLayouts(ClosedLayouts.Default);
        Children.Add(SettingsParts.Segments(Texts.Get("closed.when"), [(false, Texts.Get("closed.idle")), (true, Texts.Get("closed.playing"))], _music, music =>
        {
            _music = music;
            Refresh();
        }));
        Children.Add(SettingsParts.Stage(pill, 110));
        Children.Add(_heading);
        Children.Add(_choices);
        Children.Add(reset);

        Loaded += (_, _) =>
        {
            _state.LayoutsChanged += Refresh;
            _state.Changed += OnChanged;
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            _state.LayoutsChanged -= Refresh;
            _state.Changed -= OnChanged;
        };
    }

    private ClosedLayout Layout => _music ? _state.Layouts.Music : _state.Layouts.Idle;

    private void OnChanged(IslandSnapshot snapshot) => ShowSlots();

    private void Refresh()
    {
        ShowSlots();
        ShowChoices();
    }

    private void ShowSlots()
    {
        var face = _state.Preview(Layout);
        SlotFace?[] faces = [face.Left, face.Center, face.Right];
        ClosedSlot[] kinds = [.. Layout.All];
        for (int i = 0; i < _slots.Length; i++)
        {
            string name = ClosedSlots.Name(kinds[i]);
            AutomationProperties.SetName(_slots[i], $"{Places[i]}: {name}");
            _slots[i].Content = Face(faces[i], name);
        }
    }

    /// <summary>Üstte o anki bilgi, altında ne olduğu; bilgi yoksa yalnızca ad.</summary>
    private StackPanel Face(SlotFace? face, string name)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (face is { Slot: not ClosedSlot.Bars } && (face.Text is not null || face.Icon is not null))
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            if (face.Icon is not null)
            {
                var icon = new IconBox(_view, face.Slot == ClosedSlot.Cover ? 20 : 13, face.Slot == ClosedSlot.Cover ? 5 : 0) { Margin = new Thickness(0, 0, face.Text is null ? 0 : 5, 0) };
                icon.Set(face.Icon, Brushes.White);
                line.Children.Add(icon);
            }
            if (face.Text is not null)
                line.Children.Add(new TextBlock { Text = face.Text, FontWeight = FontWeights.SemiBold, MaxWidth = 95, TextTrimming = TextTrimming.CharacterEllipsis });
            stack.Children.Add(line);
            stack.Children.Add(new TextBlock { Text = name, FontSize = 11, Opacity = 0.65, HorizontalAlignment = HorizontalAlignment.Center });
        }
        else
        {
            stack.Children.Add(new TextBlock { Text = name, Opacity = 0.8 });
        }
        return stack;
    }

    private void ShowChoices()
    {
        var layout = Layout;
        _heading.Text = _place switch { 0 => Texts.Get("closed.leftHeading"), 1 => Texts.Get("closed.centerHeading"), _ => Texts.Get("closed.rightHeading") };
        _choices.Content = SettingsParts.Chips(Places[_place],
            Enum.GetValues<ClosedSlot>().Where(s => _music || !ClosedSlots.NeedsMusic(s)).Select(s => (s, ClosedSlots.Name(s))),
            layout.All.ElementAt(_place), slot =>
            {
                var next = _place switch { 0 => layout with { Left = slot }, 1 => layout with { Center = slot }, _ => layout with { Right = slot } };
                _state.SetLayouts(_music ? _state.Layouts with { Music = next } : _state.Layouts with { Idle = next });
            });
    }
}
