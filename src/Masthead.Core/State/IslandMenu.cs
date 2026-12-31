using Masthead.Core.Audio;
using Masthead.Core.Content;
using Masthead.Core.Power;
using Masthead.Core.Updates;

namespace Masthead.Core.State;

/// <param name="Lyrics">İçeriğin kendisi yerine sözleri görünür.</param>
public sealed record HomeCard(ContentEntry Entry, CardSlot Slot, bool Lyrics = false);

/// <summary>Ev simgesiyle açılan büyük menü.</summary>
/// <param name="Page">Seçili programın sayfası; ana sayfadaysa <c>null</c>.</param>
/// <param name="Cards">Ana sayfanın kartları.</param>
/// <param name="Pages">Üst sıradaki programlar.</param>
/// <param name="Hidden">Büyük menüde gizlenenler; okun arkasındadır.</param>
/// <param name="Extra">Açık sayfaya eşlik eden: sözler, uygulama sesleri, üstünde durulan bildirim.</param>
public sealed record IslandMenu(ContentEntry? Page, IReadOnlyList<HomeCard> Cards, IReadOnlyList<ContentEntry> Pages, IReadOnlyList<ContentEntry> Hidden, ContentEntry? Extra = null)
{
    /// <summary>Ana sayfanın altında duyurulan yeni sürüm.</summary>
    public UpdateOffer? Update { get; init; }

    /// <summary>Kullanıcının ana ekranları; kendisi dizmediyse boştur.</summary>
    public IReadOnlyList<HomeLayout> Homes { get; init; } = [];

    /// <summary><see cref="Homes"/> içinde açık olan veya son açık kalan.</summary>
    public int Home { get; init; }

    /// <summary>Üst sıranın simgeleri: aynı eklentinin sayfaları tek simgede toplanır.</summary>
    public IReadOnlyList<IReadOnlyList<ContentEntry>> Groups => [.. Pages.GroupBy(p => p.Key.ModuleId).Select(g => g.ToArray())];

    /// <param name="all">Sayfası olan bütün içerikler, sıralı.</param>
    /// <param name="home">Açılacak ana ekranın kimliği; bilinmiyorsa ilki.</param>
    public static IslandMenu Create(IReadOnlyList<ContentEntry> all, PageChoices choices, ContentKey? page = null, HomeScreens? screens = null, string? home = null)
    {
        var pinned = all.Where(e => choices.Shows(PageMenu.Big, e.Key)).ToArray();
        var homes = screens?.Layouts ?? [];
        int index = Math.Max(0, homes.Select(h => h.Id).ToList().IndexOf(home ?? ""));
        return new IslandMenu(all.FirstOrDefault(e => e.Key == page), homes.Count == 0 ? Default(pinned) : Fill(homes[index], all), pinned, [.. all.Except(pinned)])
            { Homes = homes, Home = index };
    }

    /// <returns>Sayfa veya onun yerine geçen; o an yoksa <c>null</c>.</returns>
    public static ContentEntry? Find(IReadOnlyList<ContentEntry> all, ContentKey page) =>
        all.FirstOrDefault(e => e.Key == page) ?? all.FirstOrDefault(e => e.Content.Replaces == page);

    /// <summary>Müzik (yoksa saat), söz, ses ve pil. O an olmayanın yeri boş kalmaz.</summary>
    public static IReadOnlyList<HomeCard> Default(IReadOnlyList<ContentEntry> pages)
    {
        ContentEntry? First(Func<ContentEntry, bool> match) => pages.FirstOrDefault(match);
        var cards = new List<(ContentEntry Entry, bool Lyrics)>();
        void Add(ContentEntry? entry, bool lyrics = false)
        {
            if (entry is not null)
                cards.Add((entry, lyrics));
        }
        var song = First(e => e.Content.Layout == IslandLayout.Media);
        Add(song ?? First(e => e.Content.Layout == IslandLayout.Summary));
        if (HasLyrics(song))
            Add(song, true);
        Add(First(e => e.Key == VolumeContent.Page || e.Content.Replaces == VolumeContent.Page));
        Add(First(e => e.Key.ContentId == BatteryContent.ContentId));
        // Tek sayıda kart kalınca ilki satırı doldurur.
        var slots = HomeLayout.Arrange([.. cards.Select((c, i) => new HomeTile(c.Entry.Key, i == 0 && cards.Count % 2 == 1 ? HomeLayout.Columns : HomeLayout.Columns / 2, 1))]);
        return [.. cards.Select((c, i) => new HomeCard(c.Entry, slots[i], c.Lyrics))];
    }

    /// <summary>Kullanıcının dizdiği ana ekran. O an gösterecek bir şeyi olmayan kartın yerine yanındaki genişler; ötekiler yerinden oynamaz.</summary>
    private static HomeCard[] Fill(HomeLayout home, IReadOnlyList<ContentEntry> all)
    {
        var song = all.FirstOrDefault(e => e.Content.Layout == IslandLayout.Media);
        var used = new HashSet<ContentKey>();
        var cards = new (ContentEntry Entry, bool Lyrics)?[home.Tiles.Count];
        for (int i = 0; i < cards.Length; i++)
        {
            var tile = home.Tiles[i];
            bool lyrics = tile.Page == HomeLayout.LyricsCard;
            var entry = lyrics ? HasLyrics(song) ? song : null : Find(all, tile.Page);
            // Aynı sayfanın yerine geçen, kendi kartı da varsa iki kez görünmesin.
            if (entry is not null && (lyrics || used.Add(entry.Key)))
                cards[i] = (entry, lyrics);
        }
        var slots = HomeLayout.Close(HomeLayout.Arrange(home.Tiles), i => cards[i] is null);
        return [.. cards.Zip(slots).Where(c => c.First is not null).Select(c => new HomeCard(c.First!.Value.Entry, c.Second, c.First.Value.Lyrics))];
    }

    private static bool HasLyrics(ContentEntry? song) => song?.Content is { Lyrics: not null, Timeline: not null };
}
