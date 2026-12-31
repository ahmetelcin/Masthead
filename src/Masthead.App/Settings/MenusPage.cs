using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.App.Island;
using Masthead.App.Modules;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Masthead.Core.State;

namespace Masthead.App.Settings;

/// <summary>İki menüde nelerin, hangi sırayla görüneceği.</summary>
internal sealed class MenusPage : StackPanel
{
    private readonly IslandStateMachine _state;
    private readonly ModuleSwitches _switches;
    private readonly IslandPreview _preview;
    private readonly SortableTiles _grid;
    private readonly TextBlock _note = SettingsParts.Note("");
    private readonly Dictionary<ContentKey, SettingsTile> _tiles = [];
    private ContentKey[] _keys = [];
    private PageMenu _menu = PageMenu.Big;
    /// <summary>Küçük adanın önizlemesinde görünen, son açılan sayfa.</summary>
    private ContentKey? _last;
    /// <summary>Farenin veya klavyenin üstünde durduğu kutu; önizlemede onun sayfası açılır.</summary>
    private ContentKey? _pointed;

    public MenusPage(IslandStateMachine state, ModuleSwitches switches, ContentView view, Brush tint)
    {
        (_state, _switches) = (state, switches);
        _preview = new IslandPreview(view, tint);
        _grid = new SortableTiles(3, Move);
        Children.Add(SettingsParts.Segments(Texts.Get("menus.menu"), [(PageMenu.Small, Texts.Get("menus.small")), (PageMenu.Big, Texts.Get("menu.big"))], _menu, menu =>
        {
            _menu = menu;
            RefreshTiles();
            RefreshPreview();
        }));
        // Aşağıdaki bir kutu değiştirilirken de görünür.
        Children.Add(new PinnedStage(new Viewbox { Child = _preview, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(12) }, 262, 190));
        Children.Add(_grid);
        // Kutudan değil ızgaradan çıkınca: kutular arasındaki boşlukta önizleme geri dönüp titremesin.
        _grid.MouseLeave += (_, _) => Point(null);
        Children.Add(_note);

        Loaded += (_, _) =>
        {
            _state.Changed += OnChanged;
            _state.PagesChanged += RefreshTiles;
            _switches.Changed += RefreshTiles;
            _switches.Faulted += RefreshTiles;
            RefreshTiles();
            RefreshPreview();
        };
        Unloaded += (_, _) =>
        {
            _state.Changed -= OnChanged;
            _state.PagesChanged -= RefreshTiles;
            _switches.Changed -= RefreshTiles;
            _switches.Faulted -= RefreshTiles;
        };
    }

    /// <summary>Deneme kipi: imleç oynamadan sürükler.</summary>
    internal void TestDrag(int step, Point at)
    {
        if (step == 0)
            _grid.Press(at);
        else if (step == 1)
            _grid.Drag(at);
        else if (step == 2)
            _grid.Release();
        else
            Point(_grid.InputHitTest(at) is FrameworkElement hit ? _tiles.FirstOrDefault(t => t.Value.IsAncestorOf(hit)) is { Value: not null } found ? found.Key : null : null);
    }

    private void OnChanged(IslandSnapshot snapshot) => RefreshPreview();

    private void RefreshPreview() => _preview.Update(_state, _menu, _last, _pointed,
        _pointed is { } key && !_switches.IsOn(key.ModuleId) ? Texts.Get("menus.programOff") : Texts.Get("menus.nothingNow"));

    private void Point(ContentKey? key)
    {
        if (key == _pointed || _grid.IsDragging)
            return;
        _pointed = key;
        RefreshPreview();
    }

    private SettingsTile NewTile(ContentKey key, PageInfo page)
    {
        var tile = new SettingsTile(page.Name, page.Glyph, Lit(key), on => Set(key, on));
        tile.MouseEnter += (_, _) => Point(key);
        tile.GotKeyboardFocus += (_, _) => Point(key);
        tile.LostKeyboardFocus += (_, _) =>
        {
            if (!_grid.IsMouseOver)
                Point(null);
        };
        return tile;
    }

    private void RefreshTiles()
    {
        if (_grid.IsDragging)
            return;
        var known = PageList.Known.ToDictionary(p => p.Key);
        ContentKey[] keys = [.. _state.Order.Where(k => known.ContainsKey(k) && !IsUnusedPlugin(k))];
        foreach (var key in keys)
        {
            if (!_tiles.TryGetValue(key, out var tile))
                _tiles[key] = tile = NewTile(key, known[key]);
            tile.IsChecked = Lit(key);
            tile.Note = !_switches.IsOn(key.ModuleId) ? Texts.Get("menus.programOff")
                : _state.Available.FirstOrDefault(e => e.Key == key) is { } ready ? _menu == PageMenu.Small && ready.Content.Setup ? Texts.Get("menus.setup") : null
                : _state.Available.FirstOrDefault(e => e.Content.Replaces == key) is { } page ? Texts.Format("menus.onPage", ("name", PageList.Describe(page).Name)) : known[key].Note;
        }
        if (!keys.SequenceEqual(_keys))
        {
            _keys = keys;
            _grid.Set(keys.Select(k => _tiles[k]));
        }
        _note.Text = Texts.Get("menus.note")
            + (_menu == PageMenu.Big ? " " + Texts.Get("menus.noteBig") : "");
    }

    /// <summary>Açılmamış eklentinin sayfası burada yer kaplamaz.</summary>
    private bool IsUnusedPlugin(ContentKey key) =>
        !_switches.IsOn(key.ModuleId) && _switches.Choices.Any(c => c.IsPlugin && c.Id == key.ModuleId);

    /// <summary>Kapalı programın sayfası menüde görünmez; kutusu da açık durmaz.</summary>
    private bool Lit(ContentKey key) => _switches.IsOn(key.ModuleId) && Shown(key);

    private bool Shown(ContentKey key) => _state.Choices.Shows(_menu, key);

    private void Set(ContentKey key, bool on)
    {
        if (on == Lit(key)) // Kutuyu kullanıcı değil, yenileme değiştirdi.
            return;
        _last = on ? key : null;
        if (on && !_switches.IsOn(key.ModuleId))
            _switches.Set(key.ModuleId, true);
        _state.SetChoices(_state.Choices.Set(_menu, key, on));
    }

    private void Move(SettingsTile tile, int to)
    {
        bool focused = tile.IsKeyboardFocused;
        _state.Move(_keys, _tiles.First(t => t.Value == tile).Key, to);
        if (focused)
            tile.Focus();
    }
}
