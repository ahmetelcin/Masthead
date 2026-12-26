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
        Children.Add(SettingsParts.Stage(new Viewbox { Child = _preview, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(12) }, 262));
        Children.Add(_grid);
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
        else
            _grid.Release();
    }

    private void OnChanged(IslandSnapshot snapshot) => RefreshPreview();

    private void RefreshPreview() => _preview.Update(_state, _menu, _last);

    private void RefreshTiles()
    {
        if (_grid.IsDragging)
            return;
        var known = PageList.Known.ToDictionary(p => p.Key);
        ContentKey[] keys = [.. _state.Order.Where(k => known.ContainsKey(k) && !IsUnusedPlugin(k))];
        foreach (var key in keys)
        {
            if (!_tiles.TryGetValue(key, out var tile))
                _tiles[key] = tile = new SettingsTile(known[key].Name, known[key].Glyph, Lit(key), on => Set(key, on));
            tile.IsChecked = Lit(key);
            tile.Note = !_switches.IsOn(key.ModuleId) ? Texts.Get("menus.programOff")
                : _state.Available.Any(e => e.Key == key) ? null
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
