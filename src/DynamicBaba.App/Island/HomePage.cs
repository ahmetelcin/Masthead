using System.Windows;
using System.Windows.Controls;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.State;

namespace DynamicBaba.App.Island;

/// <summary>Büyük menünün ana sayfası: her satırda iki kart, tek kalan kart satırı doldurur.</summary>
public sealed class HomePage
{
    private const double Gap = 8, Padding = 12;

    private readonly ContentView _half, _wide;
    private readonly IslandInput _input;
    private readonly double _width;
    private readonly LyricClock _clock;
    private readonly List<(HomeCard Card, Border Box, Pages.Page? Page)> _cards = [];
    private Border? _lyrics;
    private (object? Lyrics, int Index) _line;

    public HomePage(ContentView view, IslandInput input, double width)
    {
        _input = input;
        _width = width;
        ContentView Sized(double box) => view.Resized(view.Theme with { PageWidth = box - 2 * Padding });
        _half = Sized(HalfWidth);
        _wide = Sized(width);
        _clock = new LyricClock(ShowLine);
    }

    private double HalfWidth => (_width - Gap) / 2;

    /// <summary>Sağ ve alt boşluklar kartlara aittir; kenardakiler taşmasın diye geri alınır.</summary>
    public WrapPanel Root { get; } = new() { Margin = new Thickness(0, 0, -Gap, -Gap) };

    public void Update(IReadOnlyList<HomeCard> cards)
    {
        if (!cards.Select(Shape).SequenceEqual(_cards.Select(c => Shape(c.Card))))
        {
            Root.Children.Clear();
            _cards.Clear();
            _lyrics = null;
            _line = default;
            foreach (var card in cards)
            {
                var box = new Border
                {
                    Width = card.Wide ? _width : HalfWidth,
                    Height = _half.Theme.PageHeight + 2 * Padding - 4,
                    Background = ContentView.Tile,
                    CornerRadius = new CornerRadius(16),
                    Margin = new Thickness(0, 0, Gap, Gap),
                };
                if (card.Lyrics)
                    _lyrics = box;
                Root.Children.Add(box);
                _cards.Add((card, box, null));
            }
        }
        for (int i = 0; i < _cards.Count; i++)
        {
            var (_, box, page) = _cards[i];
            var card = cards[i];
            if (!card.Lyrics)
            {
                // Kaynak ikonları dar karta sığmaz, Müzik sayfasında durur.
                var entry = card.Wide ? card.Entry : card.Entry with { Content = card.Entry.Content with { Sources = null } };
                if (page?.TryUpdate(entry) != true)
                {
                    page = Pages.Page.Create(entry, card.Wide ? _wide : _half, _input);
                    box.Child = page.Root;
                }
            }
            _cards[i] = (card, box, page);
        }
        _clock.Set(_cards.Find(c => c.Card.Lyrics).Card?.Entry);
    }

    public void Stop() => _clock.Set(null);

    private static (ContentKey, bool, bool) Shape(HomeCard card) => (card.Entry.Key, card.Lyrics, card.Wide);

    private void ShowLine(int index)
    {
        if (_lyrics is null || _cards.Find(c => c.Card.Lyrics).Card?.Entry.Content.Lyrics is not { } lyrics || _line == (lyrics, index))
            return;
        _line = (lyrics, index);
        _lyrics.Child = LyricsView.Panel(_half, lyrics, index, new Size(_lyrics.Width, _lyrics.Height));
    }
}
