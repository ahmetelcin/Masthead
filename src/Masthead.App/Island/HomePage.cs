using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.App.Island;

/// <summary>Büyük menünün ana sayfası: dört dar sütunluk ızgara. Üç satırı görünür, gerisi tekerlekle kayar.</summary>
public sealed class HomePage
{
    private const double Gap = 8, Padding = 12, VerticalPadding = 10, ThumbWidth = 3, ThumbRight = -7, MinThumb = 24;
    private const int VisibleRows = 3;
    private static readonly TimeSpan SlideTime = TimeSpan.FromMilliseconds(180), Rest = TimeSpan.FromMilliseconds(350);

    private readonly ContentView _view;
    private readonly IslandInput _input;
    private readonly double _width, _unit, _row;
    private readonly LyricClock _clock;
    private readonly List<Card> _cards = [];
    private readonly Dictionary<(int Width, int Height), ContentView> _sizes = [];
    private readonly TranslateTransform _slide = new();
    private readonly Canvas _canvas = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Border _thumb = new() { Width = ThumbWidth, CornerRadius = new CornerRadius(ThumbWidth / 2), Background = ContentView.Secondary, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    private readonly TextBlock _empty;
    private Border? _lyrics;
    private (object? Lyrics, int Index) _line;
    private double _content, _offset;
    private long _scrolled;

    private sealed class Card(HomeCard shown, Border box)
    {
        public HomeCard Shown { get; set; } = shown;
        public Border Box { get; } = box;
        public Pages.Page? Page { get; set; }
        public SmallCard? Small { get; set; }
    }

    public HomePage(ContentView view, IslandInput input, double width)
    {
        _view = view;
        _input = input;
        _width = width;
        _unit = (width - (HomeLayout.Columns - 1) * Gap) / HomeLayout.Columns;
        _row = view.Theme.PageHeight + 2 * VerticalPadding;
        _clock = new LyricClock(ShowLine);
        _canvas.RenderTransform = _slide;
        // Kartların arasında da tekerlek buraya gelsin.
        // Çubuk kartların üstüne binmesin diye menünün kenar boşluğunda durur.
        _thumb.Margin = new Thickness(0, 0, ThumbRight, 0);
        _empty = new TextBlock
        {
            Text = Texts.Get("menu.homeEmpty"), Foreground = ContentView.Secondary, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            MaxWidth = width * 0.8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        Root = new Grid { Width = width, Background = Brushes.Transparent, Children = { new Grid { ClipToBounds = true, Children = { _canvas } }, _empty, _thumb } };
    }

    public Grid Root { get; }

    /// <param name="room">Menünün pencereye sığması için kullanılabilecek boy.</param>
    public void Update(IReadOnlyList<HomeCard> cards, double room)
    {
        if (!cards.Select(Shape).SequenceEqual(_cards.Select(c => Shape(c.Shown))))
        {
            _canvas.Children.Clear();
            _cards.Clear();
            _lyrics = null;
            _line = default;
            foreach (var card in cards)
            {
                var slot = card.Slot;
                var box = new Border
                {
                    Width = Across(slot.Width),
                    Height = Down(slot.Height),
                    Background = ContentView.Tile,
                    CornerRadius = new CornerRadius(16),
                };
                Canvas.SetLeft(box, slot.Column * (_unit + Gap));
                Canvas.SetTop(box, slot.Row * (_row + Gap));
                if (card.Lyrics)
                    _lyrics = box;
                _canvas.Children.Add(box);
                _cards.Add(new Card(card, box));
            }
            int rows = HomeLayout.RowsOf(cards.Select(c => c.Slot));
            _content = rows == 0 ? 0 : Down(rows);
            _canvas.Width = _width;
            _canvas.Height = _content;
        }
        for (int i = 0; i < _cards.Count; i++)
        {
            var (card, shown) = (_cards[i], cards[i]);
            card.Shown = shown;
            if (!shown.Lyrics)
                Write(card, shown);
        }
        _clock.Set(_cards.Find(c => c.Shown.Lyrics)?.Shown.Entry);
        // Kart konmamış veya kartlarının o an göstereceği bir şey yok.
        _empty.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        double height = cards.Count == 0 ? _row : Math.Min(_content, Math.Min(room, Down(VisibleRows)));
        if (Root.Height != height)
            Root.Height = height;
        MoveTo(_offset, slide: false);
    }

    public void Stop() => _clock.Set(null);

    /// <summary>Yukarı veya aşağı kaydırır.</summary>
    /// <returns>Kaydı veya az önce kaymıştı; <c>false</c> ise uçtadır ve tekerlek başka bir işe yarayabilir.</returns>
    public bool Wheel(int delta)
    {
        double before = _offset;
        MoveTo(_offset - delta / (double)Mouse.MouseWheelDeltaForOneLine * (_row + Gap) / 2, slide: true);
        if (_offset != before)
        {
            _scrolled = Environment.TickCount64;
            return true;
        }
        // Hızla uca varan tekerlek bir de ana ekran değiştirmesin.
        bool resting = Environment.TickCount64 - _scrolled > Rest.TotalMilliseconds;
        if (!resting)
            _scrolled = Environment.TickCount64;
        return !resting;
    }

    private double Across(int columns) => columns * _unit + (columns - 1) * Gap;

    private double Down(int rows) => rows * _row + (rows - 1) * Gap;

    private void MoveTo(double offset, bool slide)
    {
        double height = Root.Height, last = Math.Max(0, _content - height);
        offset = Math.Clamp(offset, 0, last);
        _thumb.Visibility = last > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (last > 0)
        {
            double thumb = Math.Max(MinThumb, height * height / _content);
            _thumb.Height = thumb;
            _thumb.Margin = new Thickness(0, (height - thumb) * offset / last, ThumbRight, 0);
        }
        if (offset == _offset)
            return;
        _offset = offset;
        _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-offset, slide ? Motion.Slide(SlideTime) : TimeSpan.Zero)
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }.Paced());
    }

    private void Write(Card card, HomeCard shown)
    {
        var (entry, slot) = (shown.Entry, shown.Slot);
        var view = Sized(slot.Width, slot.Height);
        if (slot.Width == 1 && entry.Content.Layout != IslandLayout.Apps)
        {
            if (card.Small?.TryUpdate(entry) == true)
                return;
            card.Small = new SmallCard(entry, view, _input);
            card.Box.Child = card.Small.Root;
            return;
        }
        // Kaynak ikonları dar karta sığmaz, Müzik sayfasında durur.
        if (slot.Width < HomeLayout.Columns)
            entry = entry with { Content = entry.Content with { Sources = null } };
        if (card.Page?.TryUpdate(entry) == true)
            return;
        card.Page = Pages.Page.Create(entry, view, _input);
        card.Box.Child = view.Theme.Wide
            ? new Border { Child = card.Page.Root, ClipToBounds = true, Margin = new Thickness(Padding, VerticalPadding, Padding, 4) }
            : card.Page.Root;
        card.Page.Root.VerticalAlignment = VerticalAlignment.Center;
    }

    /// <summary>Tam enli ve yüksek kart, programın büyük sayfasını gösterir.</summary>
    private ContentView Sized(int width, int height)
    {
        if (_sizes.TryGetValue((width, height), out var view))
            return view;
        bool whole = width == HomeLayout.Columns && height > 1;
        return _sizes[(width, height)] = _view.Resized(_view.Theme with
        {
            PageWidth = Across(width) - 2 * Padding,
            PageHeight = whole ? double.NaN : Down(height) - 2 * VerticalPadding,
            Wide = whole,
            MaxTextWidth = whole ? 380 : _view.Theme.MaxTextWidth,
        });
    }

    private static (ContentKey, bool, CardSlot) Shape(HomeCard card) => (card.Entry.Key, card.Lyrics, card.Slot);

    private void ShowLine(int index)
    {
        if (_lyrics is null || _cards.Find(c => c.Shown.Lyrics)?.Shown.Entry.Content.Lyrics is not { } lyrics || _line == (lyrics, index))
            return;
        _line = (lyrics, index);
        _lyrics.Child = LyricsView.Panel(Sized(2, 1), lyrics, index, new Size(_lyrics.Width, _lyrics.Height));
    }
}
