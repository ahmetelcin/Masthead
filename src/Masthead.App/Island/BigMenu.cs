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
    private static readonly TimeSpan Out = TimeSpan.FromMilliseconds(90), In = TimeSpan.FromMilliseconds(200);
    private const double Rise = 8;

    private readonly ContentView _view;
    private readonly IslandInput _input;
    private readonly Tabs _bar, _hidden;
    private readonly ActionButton _arrow;
    private readonly TranslateTransform _rise = new();
    /// <summary>Önceki sayfa yenisinin altında solar; tuvalde durduğu için menünün boyunu etkilemez.</summary>
    private readonly Border _body, _leaving = new() { IsHitTestVisible = false };
    private bool _hiddenOpen;
    private IslandMenu? _menu;
    private readonly HomePage _home;
    private WidePage? _page;
    private readonly UpdateBar _update;

    public BigMenu(ContentView view, IslandInput input)
    {
        var theme = view.Theme;
        double width = theme.MenuWidth - 2 * theme.MenuPadding;
        _input = input;
        _body = new Border { RenderTransform = _rise };
        _leaving.Width = width;
        _home = new HomePage(view, input, width);
        _update = new UpdateBar(view, input);
        _view = view.Resized(theme with { Wide = true, PageWidth = width - 8, PageHeight = double.NaN, MaxTextWidth = 380 });
        _bar = new Tabs(_view, input, named: false);
        _hidden = new Tabs(_view, input, named: true) { Margin = new Thickness(0, 6, 0, -5) };
        _arrow = new ActionButton(_view, "IslandRoundButton", showLabel: false, _ =>
        {
            _hiddenOpen = !_hiddenOpen;
            ShowTabs(_menu!);
            input.OpenMenu(_menu!.Page?.Key); // Menünün boyu yeniden ölçülsün.
        }, 11);
        var gear = new ActionButton(_view, "IslandRoundButton", showLabel: false, _ => input.OpenSettings(), 15);
        gear.Set(new IslandAction("settings", Texts.Get("menu.settings"), new IslandIcon("\uE713")));
        DockPanel.SetDock(gear, Dock.Right);
        DockPanel.SetDock(_bar, Dock.Left);
        var top = new DockPanel { Height = 30, LastChildFill = false, Children = { gear, _bar, _arrow } };
        Root = ContentView.Root(new StackPanel { Children = { top, _hidden, new Grid { Margin = new Thickness(0, 8, 0, 0), Children = { new Canvas { Children = { _leaving } }, _body } }, _update.Root } }, new Thickness(theme.MenuPadding));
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
        ShowTabs(menu);
        _update.Set(menu.Page is null ? menu.Update : null);
        if (menu.Page is not { } page)
        {
            LeavePage();
            _home.Update(menu.Cards);
            Show(_home.Root);
            Root.UpdateLayout();
            return;
        }
        _home.Stop();
        if (_page?.Key != page.Key)
        {
            LeavePage();
            _page = new WidePage(page, _view, _input);
        }
        _page!.Update(page, menu.Extra);
        Show(_page.Root);
        // Derindeki değişiklik üst öğelere ancak yerleşimle ulaşır; yoksa menü eski boyuyla ölçülür.
        Root.UpdateLayout();
    }

    /// <summary>Menü kapandı: söz saati boşuna çalışmasın, gizliler yeniden toplansın.</summary>
    public void Stop()
    {
        _home.Stop();
        LeavePage();
        _leaving.Child = null;
        _hiddenOpen = false;
    }

    private void LeavePage()
    {
        _page?.Stop();
        _page = null;
    }

    private void Show(FrameworkElement view)
    {
        if (_body.Child == view)
            return;
        var old = _body.Child;
        _body.Child = _leaving.Child = null;
        bool slides = old is not null && !Motion.Reduced;
        if (slides)
        {
            _leaving.Child = old;
            var gone = new DoubleAnimation(1, 0, Out).Paced();
            gone.Completed += (_, _) =>
            {
                if (_leaving.Child == old)
                    _leaving.Child = null;
            };
            _leaving.BeginAnimation(UIElement.OpacityProperty, gone);
        }
        _body.Child = view;
        // Eskisi iyice solmadan yenisi belirmez; yazılar üst üste okunmasın.
        _body.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimationUsingKeyFrames
        {
            KeyFrames = { new DiscreteDoubleKeyFrame(0, TimeSpan.Zero), new LinearDoubleKeyFrame(0, slides ? Out / 2 : TimeSpan.Zero), new LinearDoubleKeyFrame(1, In) },
        }.Paced());
        _rise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slides ? Rise : 0, 0, slides ? In : TimeSpan.Zero)
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }.Paced());
    }

    private void ShowTabs(IslandMenu menu)
    {
        _bar.Set([null, .. menu.Pages], menu.Page?.Key);
        _hidden.Set(menu.Hidden, menu.Page?.Key);
        _arrow.Visibility = menu.Hidden.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Açık sayfa gizlilerdense seçili simgesi görünsün.
        bool open = menu.Hidden.Count > 0 && (_hiddenOpen || menu.Hidden.Any(e => e.Key == menu.Page?.Key));
        _hidden.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _arrow.Set(new IslandAction("hidden", open ? Texts.Get("menu.hideOff") : Texts.Get("menu.showOff"), new IslandIcon(open ? "\uE70E" : "\uE70D")));
    }

    /// <summary>Program düğmeleri; boş olan ana sayfadır.</summary>
    private sealed class Tabs(ContentView view, IslandInput input, bool named) : WrapPanel
    {
        private readonly List<(ContentKey? Key, ActionButton Button)> _tabs = [];

        public void Set(IReadOnlyList<ContentEntry?> pages, ContentKey? selected)
        {
            if (!pages.Select(p => p?.Key).SequenceEqual(_tabs.Select(t => t.Key)))
            {
                Children.Clear();
                _tabs.Clear();
                foreach (var key in pages.Select(p => p?.Key))
                {
                    var button = new ActionButton(view, named ? "IslandButton" : "IslandRoundButton", named, _ => input.OpenMenu(key), named ? 12 : 15)
                        { Margin = new Thickness(0, 0, 5, named ? 5 : 0) };
                    _tabs.Add((key, button));
                    Children.Add(button);
                }
            }
            for (int i = 0; i < _tabs.Count; i++)
            {
                var (name, glyph) = pages[i] is { } page && PageList.Describe(page) is var info ? (info.Name, info.Glyph) : (Texts.Get("menu.home"), "\uE80F");
                _tabs[i].Button.Set(new IslandAction("page", name, new IslandIcon(glyph), _tabs[i].Key == selected));
            }
        }
    }
}
