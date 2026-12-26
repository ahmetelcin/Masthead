using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island;

/// <summary>
/// Büyük menü: üstte programların simgeleri, altta ana sayfanın kartları veya seçili programın sayfası.
/// Eni sabittir ki simgeler tıklanırken kaymasın; boyu içeriğe göre değişir.
/// </summary>
public sealed class BigMenu
{
    private const string HomeId = "home";
    private static readonly Duration Fade = TimeSpan.FromMilliseconds(180);

    private readonly ContentView _view;
    private readonly IslandInput _input;
    private readonly StackPanel _bar = new() { Orientation = Orientation.Horizontal, Height = 30 };
    private readonly Border _body = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly List<(ContentKey? Key, ActionButton Button)> _tabs = [];
    private readonly HomePage _home;
    private Pages.Page? _page;

    public BigMenu(ContentView view, IslandInput input)
    {
        var theme = view.Theme;
        double width = theme.MenuWidth - 2 * theme.MenuPadding;
        _input = input;
        _home = new HomePage(view, input, width);
        _view = view.Resized(theme with { PageWidth = width - 8, MaxTextWidth = 380 });
        Root = ContentView.Root(new StackPanel { Children = { _bar, _body } }, new Thickness(theme.MenuPadding));
        Root.Width = theme.MenuWidth;
        Root.Background = Brushes.Transparent;
    }

    public Border Root { get; }

    public void Update(IslandSnapshot snapshot)
    {
        var menu = snapshot.Menu!;
        UpdateBar(snapshot.Contents, menu.Page?.Key);
        if (menu.Page is not { } page)
        {
            _page = null;
            _home.Update(menu.Cards);
            Show(_home.Root);
            return;
        }
        if (_page?.TryUpdate(page) != true)
            _page = Pages.Page.Create(page, _view, _input);
        _page.Root.Margin = new Thickness(4, 0, 4, 2);
        Show(_page.Root);
    }

    /// <summary>Menü kapanınca söz saati boşuna çalışmasın.</summary>
    public void Stop() => _home.Stop();

    private void Show(FrameworkElement view)
    {
        if (_body.Child == view)
            return;
        _body.Child = view;
        _body.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Fade));
    }

    private void UpdateBar(IReadOnlyList<ContentEntry> pages, ContentKey? selected)
    {
        ContentKey?[] keys = [null, .. pages.Select(p => (ContentKey?)p.Key)];
        if (!keys.SequenceEqual(_tabs.Select(t => t.Key)))
        {
            _bar.Children.Clear();
            _tabs.Clear();
            foreach (var key in keys)
            {
                var button = new ActionButton(_view, "IslandRoundButton", showLabel: false, _ => _input.OpenMenu(key), 15) { Margin = new Thickness(0, 0, 5, 0) };
                _tabs.Add((key, button));
                _bar.Children.Add(button);
            }
        }
        for (int i = 0; i < _tabs.Count; i++)
        {
            var (name, glyph) = i == 0 ? ("Ana sayfa", "\uE80F") : IslandMenu.Describe(pages[i - 1]);
            _tabs[i].Button.Set(new IslandAction(HomeId, name, new IslandIcon(glyph), _tabs[i].Key == selected));
        }
    }
}
