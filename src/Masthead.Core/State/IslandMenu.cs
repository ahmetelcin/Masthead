using Masthead.Core.Audio;
using Masthead.Core.Content;
using Masthead.Core.Power;
using Masthead.Core.Updates;

namespace Masthead.Core.State;

/// <param name="Lyrics">İçeriğin kendisi yerine sözleri görünür.</param>
/// <param name="Wide">Satırı tek başına kaplar.</param>
public sealed record HomeCard(ContentEntry Entry, bool Lyrics = false, bool Wide = false);

/// <summary>Ev simgesiyle açılan büyük menü.</summary>
/// <param name="Page">Seçili programın sayfası; ana sayfadaysa <c>null</c>.</param>
/// <param name="Cards">Ana sayfanın kartları.</param>
/// <param name="Pages">Üst çubuktaki programlar.</param>
/// <param name="Hidden">Ok tuşunun arkasındakiler.</param>
/// <param name="Extra">Sayfaya eşlik eden içerik: sözler, uygulama sesleri veya bildirimin metni. Aynı sayfada durur.</param>
public sealed record IslandMenu(ContentEntry? Page, IReadOnlyList<HomeCard> Cards, IReadOnlyList<ContentEntry> Pages, IReadOnlyList<ContentEntry> Hidden, ContentEntry? Extra = null)
{
    /// <summary>Ana sayfanın altında duyurulan yeni sürüm.</summary>
    public UpdateOffer? Update { get; init; }

    /// <param name="all">Sayfası olan bütün içerikler, sıralı.</param>
    public static IslandMenu Create(IReadOnlyList<ContentEntry> all, PageChoices choices, ContentKey? page = null)
    {
        var pinned = all.Where(e => choices.Shows(PageMenu.Big, e.Key)).ToArray();
        return new IslandMenu(all.FirstOrDefault(e => e.Key == page), Home(pinned), pinned, [.. all.Except(pinned)]);
    }

    /// <returns>Sayfa veya onun yerine geçen; o an yoksa <c>null</c>.</returns>
    public static ContentEntry? Find(IReadOnlyList<ContentEntry> all, ContentKey page) =>
        all.FirstOrDefault(e => e.Key == page) ?? all.FirstOrDefault(e => e.Content.Replaces == page);

    /// <summary>Müzik (yoksa saat), söz, ses ve pil. O an olmayanın yeri boş kalmaz.</summary>
    public static IReadOnlyList<HomeCard> Home(IReadOnlyList<ContentEntry> pages)
    {
        ContentEntry? Find(Func<ContentEntry, bool> match) => pages.FirstOrDefault(match);
        var cards = new List<HomeCard>();
        void Add(ContentEntry? entry, bool lyrics = false)
        {
            if (entry is not null)
                cards.Add(new HomeCard(entry, lyrics));
        }
        var song = Find(e => e.Content.Layout == IslandLayout.Media);
        Add(song ?? Find(e => e.Content.Layout == IslandLayout.Summary));
        if (song?.Content is { Lyrics: not null, Timeline: not null })
            Add(song, lyrics: true);
        Add(Find(e => e.Key == VolumeContent.Page || e.Content.Replaces == VolumeContent.Page));
        Add(Find(e => e.Key.ContentId == BatteryContent.ContentId));
        // Tek sayıda kart kalınca ilki satırı doldurur.
        if (cards.Count % 2 == 1)
            cards[0] = cards[0] with { Wide = true };
        return cards;
    }
}
