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
    /// <summary>Yedeklerin listesi görünüyor.</summary>
    private bool _music, _moreOpen;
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
                (_place, _moreOpen) = (place, false);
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
            (_music, _moreOpen) = (music, false);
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
        var parts = Layout.Parts;
        for (int i = 0; i < _slots.Length; i++)
        {
            string name = parts[i].Slots.Count == 0 ? ClosedSlots.Name(ClosedSlot.Empty) : string.Join(" · ", parts[i].Slots.Select(ClosedSlots.Name));
            AutomationProperties.SetName(_slots[i], $"{Places[i]}: {name}");
            _slots[i].Content = Face(faces[i], name);
        }
    }

    /// <summary>Üstte o an görünenler, altında seçilenler; bilgi yoksa yalnızca adlar.</summary>
    private StackPanel Face(SlotFace? first, string name)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var faces = (first?.Row() ?? []).Where(f => f.Slot != ClosedSlot.Bars && (f.Text is not null || f.Icon is not null)).ToList();
        foreach (var face in faces)
        {
            double before = line.Children.Count > 0 ? 7 : 0;
            if (face.Icon is not null)
            {
                var icon = new IconBox(_view, face.Slot == ClosedSlot.Cover ? 20 : 13, face.Slot == ClosedSlot.Cover ? 5 : 0) { Margin = new Thickness(before, 0, face.Text is null ? 0 : 5, 0) };
                icon.Set(face.Icon, Brushes.White);
                line.Children.Add(icon);
                before = 0;
            }
            if (face.Text is not null)
                line.Children.Add(new TextBlock { Text = face.Text, FontWeight = FontWeights.SemiBold, MaxWidth = 95 / faces.Count, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(before, 0, 0, 0) });
        }
        if (line.Children.Count > 0)
            stack.Children.Add(line);
        stack.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = line.Children.Count > 0 ? 11 : 13.5,
            Opacity = line.Children.Count > 0 ? 0.65 : 0.8,
            MaxWidth = 122,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        return stack;
    }

    private void ShowChoices()
    {
        var part = Layout.Parts[_place];
        _heading.Text = _place switch { 0 => Texts.Get("closed.leftHeading"), 1 => Texts.Get("closed.centerHeading"), _ => Texts.Get("closed.rightHeading") };
        ClosedSlot[] all = [.. Enum.GetValues<ClosedSlot>().Where(s => _music || !ClosedSlots.NeedsMusic(s))];
        var list = new StackPanel { Children = { SettingsParts.Chips(Places[_place], all.Select(s => (s, ClosedSlots.Name(s))), part.First, slot => Set(part.WithFirst(slot))) } };
        // İkinci uzun liste birincisiyle karışmasın; istenince açılır.
        if (part.First != ClosedSlot.Empty && !_moreOpen)
        {
            var open = SettingsParts.TextButton(!part.More.Any() ? Texts.Get("closed.addMore")
                : Texts.Format("closed.moreNow", ("names", string.Join(", ", part.More.Select(ClosedSlots.Name)))), () =>
            {
                _moreOpen = true;
                ShowChoices();
                (_choices.Content as Panel)?.Children.OfType<WrapPanel>().ElementAtOrDefault(1)?.Children[0].Focus();
            });
            open.Margin = new Thickness(4, 14, 0, 0);
            list.Children.Add(open);
        }
        else if (part.First != ClosedSlot.Empty)
        {
            string more = Texts.Get("closed.more"), together = Texts.Get("closed.together");
            var chosen = part.More.ToList();
            var chips = new WrapPanel { Margin = new Thickness(4, 0, 0, 0) };
            foreach (var slot in all.Where(s => s != ClosedSlot.Empty && s != part.First))
            {
                int order = chosen.IndexOf(slot) + 1;
                string name = ClosedSlots.Name(slot);
                var chip = new ToggleButton { Content = order > 0 ? $"{order}  {name}" : name, IsChecked = order > 0 };
                chip.SetResourceReference(StyleProperty, "Chip");
                AutomationProperties.SetName(chip, $"{more}: {name}");
                // Click değil: ekran okuyucu yalnızca işareti değiştirir.
                chip.Checked += (_, _) => Set(part.Toggle(slot));
                chip.Unchecked += (_, _) => Set(part.Toggle(slot));
                chips.Children.Add(chip);
            }
            list.Children.Add(SettingsParts.Heading(more));
            list.Children.Add(chips);
            list.Children.Add(SettingsParts.Note(Texts.Get("closed.moreNote")));
            if (chosen.Count > 0)
            {
                list.Children.Add(SettingsParts.Heading(together));
                list.Children.Add(SettingsParts.Chips(together, Enumerable.Range(1, Math.Min(part.Slots.Count, SlotChoice.MaxTogether)).Select(n => (n, $"{n}")), part.Together, n => Set(part.WithTogether(n))));
            }
        }
        // Her basışta yeniden kurulur; klavyeyle seçen aynı yerde kalsın.
        int row = -1, focused = -1;
        WrapPanel[] rows = [.. (_choices.Content as Panel)?.Children.OfType<WrapPanel>() ?? []];
        for (int i = 0; i < rows.Length && focused < 0; i++)
            (row, focused) = (i, rows[i].Children.OfType<UIElement>().ToList().FindIndex(c => c.IsKeyboardFocused));
        _choices.Content = list;
        if (focused < 0 || list.Children.OfType<WrapPanel>().ElementAtOrDefault(row) is not { } same || focused >= same.Children.Count)
            return;
        list.UpdateLayout();
        same.Children[focused].Focus();
    }

    private void Set(SlotChoice choice)
    {
        var layout = Layout;
        var next = _place switch { 0 => layout with { Left = choice }, 1 => layout with { Center = choice }, _ => layout with { Right = choice } };
        _state.SetLayouts(_music ? _state.Layouts with { Music = next } : _state.Layouts with { Idle = next });
    }
}
