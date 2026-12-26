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
public sealed record IslandMenu(ContentEntry? Page, IReadOnlyList<HomeCard> Cards)
{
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

    /// <summary>Üst çubukta programı tanıtan ad ve simge; başlığı değişse de sabit kalır.</summary>
    public static (string Name, string Glyph) Describe(ContentEntry entry) => entry.Content switch
    {
        { Layout: IslandLayout.Media } => ("Müzik", "\uE8D6"),
        { Layout: IslandLayout.Summary } => ("Saat", "\uE823"),
        _ when entry.Key.ContentId == VolumeContent.ContentId => ("Ses", "\uE767"),
        _ when entry.Key.ContentId == BatteryContent.ContentId => ("Pil", "\uE83F"),
        _ when entry.Key.ContentId == Asus.AsusContent.ContentId => ("G-Helper", entry.Content.Icon?.Glyph ?? Unknown),
        var c => (c.Title, c.Icon?.Glyph ?? Unknown),
    };

    private const string Unknown = "\uE71D";
}
