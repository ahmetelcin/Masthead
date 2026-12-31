using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Masthead.App.Island.Pages;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.App.Island;

/// <summary>
/// Büyük menüde bir programın sayfası. Küçük adada ayrı menüde duran ek (sözler, uygulama sesleri,
/// bildirimin metni) burada aynı sayfadadır.
/// </summary>
public sealed class WidePage
{
    /// <summary>Ayrıntısı yanda duran listenin eni.</summary>
    public const double ListWidth = 244;
    private const double Gap = 10, DetailPadding = 11, DetailHeight = 200, LyricsHeight = 150;

    private readonly IslandInput _input;
    private readonly ContentView _pageView, _extraView;
    private readonly bool _isInbox;
    private readonly Border _main = new(), _extra = new();
    private readonly TextBlock _heading, _hint;
    private readonly LyricsScroll _lyrics;
    private Pages.Page? _page, _extraPage;

    public WidePage(ContentEntry page, ContentView view, IslandInput input)
    {
        Key = page.Key;
        _input = input;
        _isInbox = HasDetails(page.Content);
        double width = view.Theme.PageWidth, detail = width - ListWidth - Gap;
        _pageView = _isInbox ? view.Resized(view.Theme with { PageWidth = ListWidth }) : view;
        _extraView = _isInbox ? view.Resized(view.Theme with { PageWidth = detail - 2 * DetailPadding, MaxTextWidth = detail - 2 * DetailPadding }) : view;
        _lyrics = new LyricsScroll(view, width, LyricsHeight);
        _heading = view.Text(13, Brushes.White, FontWeights.SemiBold);
        _heading.Margin = new Thickness(0, 0, 0, 6);
        _hint = view.Text(12, ContentView.Secondary, FontWeights.Normal, Texts.Get("notice.hover"));
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        if (_isInbox)
        {
            // Mesaj yanda: ona giderken öteki satırların üstünden geçilmez.
            _main.VerticalAlignment = VerticalAlignment.Top;
            _extra.Width = detail;
            _extra.MinHeight = DetailHeight;
            _extra.Margin = new Thickness(Gap, 0, 0, 0);
            _extra.Padding = new Thickness(DetailPadding, 9, DetailPadding, DetailPadding);
            _extra.Background = ContentView.Tile;
            _extra.CornerRadius = new CornerRadius(14);
            Root = new StackPanel { Orientation = Orientation.Horizontal, Children = { _main, _extra } };
        }
        else
        {
            _extra.Margin = new Thickness(0, Gap, 0, 0);
            Root = new StackPanel { Children = { _main, _extra } };
        }
        Root.Margin = new Thickness(4, 0, 4, 2);
    }

    public ContentKey Key { get; }

    /// <summary>Satırların ayrıntısı yanda açılır; ayrıntısı olmayan liste bütün eni kullanır.</summary>
    private static bool HasDetails(IslandContent content) => content.Layout == IslandLayout.Inbox && content.Rows?.Any(r => r.Peek is not null) == true;

    /// <returns><c>false</c> ise yeni sayfa kurulmalı.</returns>
    public bool Fits(ContentEntry page) => page.Key == Key && HasDetails(page.Content) == _isInbox;

    public StackPanel Root { get; }

    public ReplyBox? Reply => (_extraPage as DetailPage)?.Reply ?? (_page as CalendarPage)?.Reply;

    /// <param name="extra">Sayfaya eşlik eden içerik.</param>
    public void Update(ContentEntry page, ContentEntry? extra)
    {
        if (_page?.TryUpdate(page) != true)
            _main.Child = (_page = Pages.Page.Create(page, _pageView, _input)).Root;

        bool sung = extra?.Content.Lyrics is not null;
        _lyrics.Set(sung ? extra : null);
        if (sung)
        {
            _extraPage = null;
            _extra.Child = _lyrics;
        }
        else if (extra is null)
        {
            _extraPage = null;
            _extra.Child = _isInbox ? _hint : null;
            (_page as InboxPage)?.PeekFirst();
        }
        else if (_extraPage?.TryUpdate(extra) != true)
        {
            _extraPage = Pages.Page.Create(extra, _extraView, _input);
            _heading.Text = extra.Content.Title;
            (_heading.Parent as Panel)?.Children.Clear();
            // Ayrıntı sayfası başlığını kendi yazar.
            _extra.Child = _isInbox || extra.Content.Layout == IslandLayout.Detail ? _extraPage.Root : new StackPanel { Children = { _heading, _extraPage.Root } };
        }
        if (extra is not null)
            (_page as InboxPage)?.Peeked(extra.Content.OfRow);
        _extra.Visibility = _extra.Child is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Görünmüyorken söz saati işlemesin.</summary>
    public void Stop() => _lyrics.Set(null);
}
