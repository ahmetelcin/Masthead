using DynamicBaba.Core.Audio;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Power;
using DynamicBaba.Core.Sonar;

namespace DynamicBaba.Core.State;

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
    /// <param name="all">Sayfası olan bütün içerikler, sıralı.</param>
    public static IslandMenu Create(IReadOnlyList<ContentEntry> all, PageChoices choices, ContentKey? page = null)
    {
        var pinned = all.Where(e => choices.Shows(PageMenu.Big, e.Key)).ToArray();
        return new IslandMenu(all.FirstOrDefault(e => e.Key == page), Home(pinned), pinned, [.. all.Except(pinned)]);
    }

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
        // Sonar açıkken ana ses onun sayfasındadır.
        Add(Find(e => e.Key.ContentId == VolumeContent.ContentId) ?? Find(e => e.Key.ContentId == SonarContent.ContentId));
        Add(Find(e => e.Key.ContentId == BatteryContent.ContentId));
        // Tek sayıda kart kalınca ilki satırı doldurur.
        if (cards.Count % 2 == 1)
            cards[0] = cards[0] with { Wide = true };
        return cards;
    }
}
