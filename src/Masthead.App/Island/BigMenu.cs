using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Masthead.App.Modules;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>
/// Büyük menü: üstte programların simgeleri, altta ana sayfanın kartları veya seçili programın sayfası.
/// Eni sabittir ki simgeler tıklanırken kaymasın; boyu içeriğe göre değişir.
/// </summary>
public sealed class BigMenu
{
    private static readonly TimeSpan Out = TimeSpan.FromMilliseconds(80), In = TimeSpan.FromMilliseconds(220);
    /// <summary>Bir simgenin aralığıyla birlikte eni.</summary>
    private const double Rise = 8, BodyTop = 8, Slot = 33;
    /// <summary>Ana ekranlar yerinde durur; ama ötekilere en az bu kadar yer kalmalı.</summary>
    private const int LeastSlots = 6;

    private readonly ContentView _view;
    private readonly IslandInput _input;
    private readonly Tabs _homes, _bar, _hidden, _inner;
    private readonly ActionButton _arrow, _back, _next;
    /// <summary>Üst satırın görünen parçası; oklarla değişir.</summary>
    private int _part;
    private ContentKey? _shown;
    private readonly TranslateTransform _rise = new();
    /// <summary>Önceki sayfa yenisinin altında solar; tuvalde durduğu için menünün boyunu etkilemez.</summary>
    private readonly Border _body, _leaving = new() { IsHitTestVisible = false };
    private bool _hiddenOpen;
    /// <summary>Menü yeni açıldı: içindeki bir önceki sayfadan geçiş yapılmaz.</summary>
    private bool _opening = true;
    /// <summary>Üst satırlar bu geçişte ne kadar uzadı.</summary>
    private double _grown;
    /// <summary>Sekmeleri görünen eklenti.</summary>
    private string? _group;
    private IslandMenu? _menu;
    private readonly StackPanel _top;
    private readonly double _width;
    /// <summary>Ana ekran değişince yenisi kurulur ki sayfa gibi geçiş yapsın.</summary>
    private HomePage _home;
    private ContentKey? _homeKey;
    private readonly ContentView _cards;
    private WidePage? _page;
    private readonly UpdateBar _update;

    public BigMenu(ContentView view, IslandInput input)
    {
        var theme = view.Theme;
        double width = theme.MenuWidth - 2 * theme.MenuPadding;
        _input = input;
        _body = new Border { RenderTransform = _rise };
        _leaving.Width = width;
        (_width, _cards) = (width, view);
        _home = new HomePage(view, input, width);
        _update = new UpdateBar(view, input);
        _view = view.Resized(theme with { Wide = true, PageWidth = width - 8, PageHeight = double.NaN, MaxTextWidth = 380 });
        _homes = new Tabs(_view, input, named: false);
        _bar = new Tabs(_view, input, named: false);
        (_back, _next) = (Turn(-1, Texts.Get("menu.previous"), "\uE76B"), Turn(1, Texts.Get("menu.next"), "\uE76C"));
        _hidden = new Tabs(_view, input, named: true) { Margin = new Thickness(0, 6, 0, -5) };
        _inner = new Tabs(_view, input, named: true) { Margin = new Thickness(4, 6, 0, -5) };
        _arrow = new ActionButton(_view, "IslandRoundButton", showLabel: false, _ =>
        {
            _hiddenOpen = !_hiddenOpen;
            ShowTabs(_menu!);
            input.OpenMenu(_menu!.Page?.Key); // Menünün boyu yeniden ölçülsün.
        }, 11);
        var gear = new ActionButton(_view, "IslandRoundButton", showLabel: false, _ => input.OpenSettings(), 15);
        gear.Set(new IslandAction("settings", Texts.Get("menu.settings"), new IslandIcon("\uE713")));
        DockPanel.SetDock(gear, Dock.Right);
        gear.VerticalAlignment = _arrow.VerticalAlignment = VerticalAlignment.Top;
        var bar = new DockPanel { MinHeight = 30, Margin = new Thickness(0, 0, 0, -3), LastChildFill = false, Children = { gear, _homes, _back, _bar, _next, _arrow } };
        _top = new StackPanel { Children = { bar, _hidden, _inner } };
        Root = ContentView.Root(new StackPanel { Children = { _top, new Grid { Margin = new Thickness(0, BodyTop, 0, 0), Children = { new Canvas { Children = { _leaving } }, _body } }, _update.Root } }, new Thickness(theme.MenuPadding));
        Root.Width = theme.MenuWidth;
        Root.Background = Brushes.Transparent;
    }

    public Border Root { get; }

    public ReplyBox? Reply => _page?.Reply;

    public void Update(IslandSnapshot snapshot)
    {
        // Yazılan kutu, arada gelen mesajla veya silinen bildirimle kaybolmasın.
        if (snapshot.Typing)
            return;
        var menu = _menu = snapshot.Menu!;
        double top = _top.DesiredSize.Height;
        string? group = _group;
        ShowTabs(menu);
        _top.Measure(new Size(_width, double.PositiveInfinity));
        _grown = _top.DesiredSize.Height - top;
        // Sekmeler yeni sayfanındır; eskisi solarken onun üstünde belirmesin.
        if (_group is not null && _group != group)
            Appear(_inner, slides: !_opening && !Motion.Reduced);
        _update.Set(menu.Page is null ? menu.Update : null);
        if (menu.Page is not { } page)
        {
            LeavePage();
            ContentKey? home = menu.Homes.Count > 0 ? menu.Homes[menu.Home].Key : null;
            if (home != _homeKey)
            {
                _home.Stop();
                (_home, _homeKey) = (new HomePage(_cards, _input, _width), home);
            }
            _home.Update(menu.Cards, Room());
            Show(_home.Root);
            Root.UpdateLayout();
            return;
        }
        _home.Stop();
        if (_page?.Fits(page) != true)
        {
            LeavePage();
            _page = new WidePage(page, _view, _input);
        }
        _page!.Update(page, menu.Extra);
        Show(_page.Root);
        // Derindeki değişiklik üst öğelere ancak yerleşimle ulaşır; yoksa menü eski boyuyla ölçülür.
        Root.UpdateLayout();
    }

    /// <summary>Tekerlek ana sayfayı kaydırır; uçtaysa yandaki ana ekrana geçilebilir.</summary>
    public bool Wheel(int delta) => _home.Wheel(delta);

    /// <summary>Simgeler ve güncelleme satırından ana sayfaya kalan boy; menü pencereden taşmasın.</summary>
    private double Room()
    {
        var free = new Size(_width, double.PositiveInfinity);
        _top.Measure(free);
        _update.Root.Measure(free);
        var theme = _cards.Theme;
        return Math.Max(0, theme.WindowHeight - 2 * theme.TopMargin - 2 * theme.MenuPadding - BodyTop - _top.DesiredSize.Height - _update.Root.DesiredSize.Height);
    }

    /// <summary>Menü kapandı: söz saati boşuna çalışmasın, gizliler yeniden toplansın.</summary>
    public void Stop()
    {
        _home.Stop();
        LeavePage();
        _leaving.Child = null;
        _hiddenOpen = false;
        _opening = true;
        // Yeniden açılınca ilk simgeler ya da açık sayfanınki görünsün.
        (_part, _shown) = (0, null);
    }

    private void LeavePage()
    {
        _page?.Stop();
        _page = null;
    }

    private void Show(FrameworkElement view)
    {
        bool opening = _opening;
        _opening = false;
        if (_body.Child == view)
            return;
        var old = _body.Child;
        _body.Child = _leaving.Child = null;
        bool slides = old is not null && !opening && !Motion.Reduced;
        if (slides)
        {
            _leaving.Child = old;
            // Üstte sekme satırı açılsa da kapansa da eski sayfa olduğu yerde solar.
            Canvas.SetTop(_leaving, -_grown);
            var gone = new DoubleAnimation(1, 0, Out).Paced();
            gone.Completed += (_, _) =>
            {
                if (_leaving.Child == old)
                    _leaving.Child = null;
            };
            _leaving.BeginAnimation(UIElement.OpacityProperty, gone);
        }
        _body.Child = view;
        Appear(_body, slides);
        _rise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slides ? Rise : 0, 0, slides ? In : TimeSpan.Zero)
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }.Paced());
    }

    /// <summary>Eskisi solmadan yenisi belirmez; yazılar üst üste okunmasın.</summary>
    private static void Appear(UIElement element, bool slides) => element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimationUsingKeyFrames
    {
        KeyFrames = { new DiscreteDoubleKeyFrame(0, TimeSpan.Zero), new LinearDoubleKeyFrame(0, slides ? Out : TimeSpan.Zero), new LinearDoubleKeyFrame(1, In) },
    }.Paced());

    private void ShowTabs(IslandMenu menu)
    {
        PageInfo?[] homes = menu.Homes.Count == 0 ? [null] : [.. menu.Homes.Select((h, i) => new PageInfo(h.Key, NameOf(h, i), h.Glyph))];
        var selected = menu.Page?.Key ?? (menu.Homes.Count > 0 ? menu.Homes[menu.Home].Key : null);
        // Dişli, gizlileri açan ok ve kalan yere sığan simgeler.
        int slots = (int)((_width - 28) / Slot) - (menu.Hidden.Count > 0 ? 1 : 0);
        ContentEntry[][] groups = [.. menu.Groups.Select(PageList.InOwnOrder)];
        PageInfo?[] pages = [.. groups.Select(PageList.Describe)];
        // Eklentinin hangi sayfası açık olursa olsun üstte onun simgesi seçilidir.
        var group = Array.Find(groups, g => g.Any(e => e.Key == selected));
        var chosen = group?[0].Key ?? selected;
        if (homes.Length > slots - LeastSlots)
            (homes, pages) = ([], [.. homes, .. pages]);
        var parts = TabStrip.Split(pages.Length, slots - homes.Length);
        int at = Array.FindIndex(pages, p => p?.Key == chosen);
        // Oklarla gezerken arada gelen bir değişiklik başa döndürmesin.
        if (chosen != _shown && at >= 0)
            _part = TabStrip.Of(at, parts);
        _shown = chosen;
        _part = Math.Clamp(_part, 0, parts.Count - 1);
        _homes.Set(homes, selected);
        _bar.Set(pages[parts[_part]], chosen);
        _inner.Set(group is { Length: > 1 } ? [.. group.Select(PageList.Describe)] : [], selected);
        _group = group is { Length: > 1 } ? group[0].Key.ModuleId : null;
        _inner.Visibility = group is { Length: > 1 } ? Visibility.Visible : Visibility.Collapsed;
        _back.Visibility = _part > 0 ? Visibility.Visible : Visibility.Collapsed;
        _next.Visibility = _part < parts.Count - 1 ? Visibility.Visible : Visibility.Collapsed;
        _hidden.Set([.. menu.Hidden.Select(PageList.Describe)], selected);
        _arrow.Visibility = menu.Hidden.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Açık sayfa gizlilerdense seçili simgesi görünsün.
        bool open = menu.Hidden.Count > 0 && (_hiddenOpen || menu.Hidden.Any(e => e.Key == menu.Page?.Key));
        _hidden.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _arrow.Set(new IslandAction("hidden", open ? Texts.Get("menu.hideOff") : Texts.Get("menu.showOff"), new IslandIcon(open ? "\uE70E" : "\uE70D")));
    }

    /// <summary>Üst satırı bir parça kaydıran ok; açık sayfayı değiştirmez.</summary>
    private ActionButton Turn(int step, string name, string glyph)
    {
        var button = new ActionButton(_view, "IslandRoundButton", showLabel: false, _ =>
        {
            _part += step;
            ShowTabs(_menu!);
        }, 11) { Margin = new Thickness(0, 0, 5, 5), VerticalAlignment = VerticalAlignment.Top };
        button.Set(new IslandAction("turn", name, new IslandIcon(glyph)));
        return button;
    }

    /// <param name="index">Adı yoksa sırasıyla adlandırılır.</param>
    internal static string NameOf(HomeLayout home, int index) => home.Name ?? Texts.Format("homes.one", ("number", index + 1));

    /// <summary>Program düğmeleri; boş olan ana sayfadır.</summary>
    private sealed class Tabs(ContentView view, IslandInput input, bool named) : WrapPanel
    {
        private readonly List<(ContentKey? Key, ActionButton Button)> _tabs = [];

        public void Set(IReadOnlyList<PageInfo?> pages, ContentKey? selected)
        {
            if (!pages.Select(p => p?.Key).SequenceEqual(_tabs.Select(t => t.Key)))
            {
                Children.Clear();
                _tabs.Clear();
                foreach (var key in pages.Select(p => p?.Key))
                {
                    var button = new ActionButton(view, named ? "IslandButton" : "IslandRoundButton", named, _ => input.OpenMenu(key), named ? 12 : 15)
                        { Margin = new Thickness(0, 0, 5, 5) };
                    _tabs.Add((key, button));
                    Children.Add(button);
                }
            }
            for (int i = 0; i < _tabs.Count; i++)
            {
                var (name, icon) = pages[i] is { } page ? (page.Name, page.Icon) : (Texts.Get("menu.home"), new IslandIcon("\uE80F"));
                _tabs[i].Button.Set(new IslandAction("page", name, icon, _tabs[i].Key == selected));
            }
        }
    }
}
