using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicBaba.App.Island.Pages;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island;

/// <summary>Açık panel: hep aynı boyda, solda değişen sayfa, sağda yerinde duran noktalar.</summary>
public sealed class PanelView
{
    private readonly ContentView _view;
    private readonly IslandInput _input;
    private readonly ContentSwitcher _pages;
    private readonly PageRail _rail;
    private Pages.Page? _page;
    private (bool Notification, ContentKey? Key) _shown;
    private int _index;

    public PanelView(ContentView view, IslandInput input, IslandAnimator animator)
    {
        _view = view;
        _input = input;
        var theme = view.Theme;
        _pages = new ContentSwitcher(animator);
        _rail = new PageRail(input, theme.PanelHeight - 16, view.Accent)
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 5, 0),
        };
        Root = new Grid
        {
            Width = theme.PanelWidth,
            Height = theme.PanelHeight,
            UseLayoutRounding = true,
            Background = Brushes.Transparent,
            Children = { _pages, _rail },
        };
    }

    public Grid Root { get; }

    public void Update(IslandSnapshot snapshot)
    {
        _rail.Update(snapshot);
        if (snapshot.Page is not { } page)
            return;
        var shown = (snapshot.ShowsNotificationPage, page.Key);
        bool same = _page is not null && shown == _shown;
        if (!same || !_page!.TryUpdate(page))
            _page = Pages.Page.Create(page, _view, _input);
        // Sıra değişince aynı sayfa kalır; yön yalnızca başka sayfaya geçerken anlamlıdır.
        int direction = same || _shown.Key is null ? 0 : Math.Sign(snapshot.PageIndex - _index);
        _shown = shown;
        _index = snapshot.PageIndex;
        _pages.Show(shown, _page.Root, direction: direction);
    }

    public void ApplyFrame()
    {
        var theme = _view.Theme;
        _pages.ApplyFrame(theme.PagePadding + theme.PageWidth / 2, theme.PanelHeight / 2, theme.PageWidth, theme.PanelHeight);
    }
}
