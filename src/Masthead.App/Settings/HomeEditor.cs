using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Masthead.App.Island;
using Masthead.App.Modules;
using Masthead.Core.Audio;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Masthead.Core.Power;
using Masthead.Core.State;
using static Masthead.App.Settings.SettingsParts;

namespace Masthead.App.Settings;

/// <summary>Büyük menünün ana ekranları: kartları, yerleri ve boyları.</summary>
internal sealed class HomeEditor : StackPanel
{
    private const double GridWidth = 560;

    private readonly IslandStateMachine _state;
    private readonly ModuleSwitches _switches;
    private readonly HomeGrid _grid = new(GridWidth) { Margin = new Thickness(4, 6, 4, 4), HorizontalAlignment = HorizontalAlignment.Left };
    private string _home;
    private ContentKey? _selected;

    public HomeEditor(IslandStateMachine state, ModuleSwitches switches)
    {
        (_state, _switches) = (state, switches);
        _home = Screens.Layouts[0].Id;
        _grid.Selected += page =>
        {
            _selected = page;
            Build();
        };
        _grid.Moved += (page, index) => Set(Screens.MoveTile(_home, page, index), page);
        _grid.Resized += (page, width, height) => Set(Screens.Resize(_home, page, width, height), page);
        _grid.Removed += page => Set(Screens.RemoveTile(_home, page), null);
        Build();
    }

    /// <summary>Kullanıcı henüz dizmediyse adanın kendi ana ekranından başlanır; ilk değişiklikte onun olur.</summary>
    private HomeScreens Screens => _state.Homes.Layouts.Count > 0 ? _state.Homes
        : HomeScreens.Start(PageList.Known[0].Key, VolumeContent.Page, new(BatteryContent.ContentId, BatteryContent.ContentId));

    /// <summary>Deneme kipi: imleç oynamadan sürükler.</summary>
    internal void TestDrag(int step, Point at)
    {
        if (step is 0 or 4)
        {
            var tiles = Screens.Find(_home)!.Tiles;
            _grid.Press(tiles[(int)at.X % tiles.Count].Page, default, resizing: step == 4);
        }
        else if (step == 1)
            _grid.Drag(at);
        else
            _grid.Release();
    }

    private void Set(HomeScreens next, ContentKey? selected)
    {
        _selected = selected;
        _state.SetHomes(next);
        Build();
    }

    private void Build()
    {
        var screens = Screens;
        var layouts = screens.Layouts.ToList();
        var home = screens.Find(_home) ?? layouts[0];
        _home = home.Id;
        if (home.Tiles.All(t => t.Page != _selected))
            _selected = null;

        Children.Clear();
        Children.Add(Chips(Texts.Get("homes.title"), layouts.Select((l, i) => (l.Id, BigMenu.NameOf(l, i))), _home, id =>
        {
            _home = id;
            Build();
        }));
        var create = new WrapPanel { Children = { TextButton(Texts.Get("homes.new"), () => Create(null)), TextButton(Texts.Get("homes.copy"), () => Create(_home)) } };
        if (layouts.Count > 1)
            create.Children.Add(AskFirst(Texts.Get("homes.remove"), () => Set(Screens.Remove(_home), null)));
        Children.Add(create);
        _grid.Set(home.Tiles, _selected, Describe);
        Children.Add(_grid);
        Children.Add(Note(home.Tiles.Count == 0 ? Texts.Get("homes.empty") : Texts.Get("homes.note")));
        if (home.Tiles.FirstOrDefault(t => t.Page == _selected) is { } tile)
            Children.Add(Tile(tile));

        Children.Add(Heading(Texts.Get("homes.add")));
        // Açılmamış eklentinin sayfası burada yer kaplamaz.
        var pages = PageList.Known.Where(p => _switches.IsOn(p.Key.ModuleId)).Select(p => p.Key).Append(HomeLayout.LyricsCard)
            .Where(k => home.Tiles.All(t => t.Page != k)).ToArray();
        Children.Add(pages.Length == 0 ? Note(Texts.Get("homes.all")) : Tiles(3, pages.Select(page =>
        {
            var (name, glyph) = Describe(page);
            return new SettingsTile(name, glyph, false, _ => Set(Screens.AddTile(_home, new(page, 2, 1)), page));
        })));

        Children.Add(Heading(Texts.Get("homes.look")));
        Children.Add(Field(Texts.Get("homes.name"), Texts.Get("homes.rename"), name =>
        {
            Set(Screens.Describe(_home, name, Screens.Find(_home)!.Glyph), _selected);
            return null;
        }, home.Name ?? ""));
        var glyphs = Chips(Texts.Get("homes.icon"), HomeLayout.Glyphs.Select(g => (g, g)), home.Glyph, glyph => Set(Screens.Describe(_home, home.Name, glyph), _selected));
        glyphs.Margin = new Thickness(4, 8, 0, 0);
        for (int i = 0; i < glyphs.Children.Count; i++)
        {
            var chip = (RadioButton)glyphs.Children[i];
            chip.SetResourceReference(Control.FontFamilyProperty, "Icons");
            AutomationProperties.SetName(chip, Texts.Format("homes.iconOne", ("number", i + 1)));
        }
        Children.Add(glyphs);
        if (_state.Homes.Layouts.Count > 0)
        {
            Children.Add(AskFirst(Texts.Get("homes.reset"), () => Set(HomeScreens.Default, null)));
            Children.Add(Note(Texts.Get("homes.resetNote")));
        }
    }

    /// <summary>Geri alınamayan düğme: ilk basışta sorar, ikincide yapar.</summary>
    private static Button AskFirst(string text, Action click)
    {
        bool asked = false;
        Button? button = null;
        button = TextButton(text, () =>
        {
            if (asked)
            {
                click();
                return;
            }
            asked = true;
            button!.Content = Texts.Format("homes.sure", ("action", text));
        });
        button.LostKeyboardFocus += (_, _) => (asked, button.Content) = (false, text);
        return button;
    }

    private void Create(string? copyOf)
    {
        var (next, id) = Screens.Add(copyOf);
        _home = id;
        Set(next, null);
    }

    private StackPanel Tile(HomeTile tile)
    {
        var (name, _) = Describe(tile.Page);
        void Resize(int width, int height) => Set(Screens.Resize(_home, tile.Page, width, height), tile.Page);
        var sizes = new WrapPanel
        {
            Children =
            {
                Step(Texts.Get("homes.width"), tile.Width, HomeLayout.MinWidth(tile.Page), HomeLayout.Columns, v => Resize(v, tile.Height)),
                Step(Texts.Get("homes.height"), tile.Height, 1, HomeLayout.MaxHeight, v => Resize(tile.Width, v)),
                TextButton(Texts.Get("homes.take"), () => Set(Screens.RemoveTile(_home, tile.Page), null)),
            },
        };
        return Stack(Heading(name), sizes, Tiles(1, [new SettingsTile(Texts.Get("homes.shared"), "\uE8A9", Screens.IsShared(tile.Page),
            on => Set(Screens.Share(_home, tile.Page, on), tile.Page)) { Note = Texts.Get("homes.sharedNote") }]));
    }

    private static StackPanel Step(string name, int value, int min, int max, Action<int> set)
    {
        Button Button(string glyph, string label, int next)
        {
            var button = TextButton(glyph, () => set(next));
            button.SetResourceReference(Control.FontFamilyProperty, "Icons");
            button.IsEnabled = next >= min && next <= max;
            button.Opacity = button.IsEnabled ? 1 : 0.4;
            AutomationProperties.SetName(button, label);
            return button;
        }
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 14, 0),
            Children =
            {
                new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) },
                Button("\uE738", Texts.Format("homes.less", ("name", name)), value - 1),
                new TextBlock { Text = $"{value}", FontWeight = FontWeights.SemiBold, MinWidth = 14, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                Button("\uE710", Texts.Format("homes.more", ("name", name)), value + 1),
            },
        };
    }

    private static (string Name, string Glyph) Describe(ContentKey page) => page == HomeLayout.LyricsCard ? (Texts.Get("homes.lyrics"), "\uE90B")
        : PageList.Known.FirstOrDefault(p => p.Key == page) is { } known ? (known.Name, known.Glyph) : (page.ContentId, "\uE71D");
}
