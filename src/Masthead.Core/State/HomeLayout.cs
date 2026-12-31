using Masthead.Core.Content;

namespace Masthead.Core.State;

/// <summary>Kartın ızgaradaki yeri; birim, en küçük kartın eni ve boyudur.</summary>
public readonly record struct CardSlot(int Column, int Row, int Width, int Height);

/// <param name="Page">Gösterdiği sayfa; sözler için <see cref="HomeLayout.LyricsCard"/>.</param>
public sealed record HomeTile(ContentKey Page, int Width, int Height);

/// <summary>Kullanıcının dizdiği bir ana ekran. Kartlar sırayla ilk sığdıkları yere yerleşir; aşağı doğru sınır yoktur.</summary>
/// <param name="Name">Kullanıcının verdiği ad; boşsa sırasıyla adlandırılır.</param>
public sealed record HomeLayout(string Id, string? Name, string Glyph, IReadOnlyList<HomeTile> Tiles)
{
    public const int Columns = 4, MaxHeight = 3, MaxName = 24;
    public const string ModuleId = "home", DefaultGlyph = "\uE80F";

    /// <summary>Seçilebilen simgeler.</summary>
    public static IReadOnlyList<string> Glyphs { get; } = [DefaultGlyph, "\uE7FC", "\uE8D6", "\uE821", "\uE7BE", "\uE734", "\uEB51", "\uE945", "\uE708", "\uE774"];

    /// <summary>Çalan şarkının sözleri; ayrı bir sayfası olmadığı için kendi kimliği vardır.</summary>
    public static ContentKey LyricsCard { get; } = new(ModuleId, "lyrics");

    /// <summary>Menüde ana ekranın kimliği.</summary>
    public ContentKey Key => new(ModuleId, Id);

    /// <summary>Sözlerin satırı bundan dar karta sığmaz.</summary>
    public static int MinWidth(ContentKey page) => page == LyricsCard ? 2 : 1;

    public static HomeTile Clamp(HomeTile tile) => tile with
    {
        Width = Math.Clamp(tile.Width, MinWidth(tile.Page), Columns),
        Height = Math.Clamp(tile.Height, 1, MaxHeight),
    };

    /// <summary>Kartları sırayla, her birini sığdığı en üstteki en soldaki yere koyar.</summary>
    public static CardSlot[] Arrange(IReadOnlyList<HomeTile> tiles)
    {
        var rows = new List<bool[]>();
        bool Free(int row, int column) => row >= rows.Count || !rows[row][column];
        var slots = new CardSlot[tiles.Count];
        for (int i = 0; i < tiles.Count; i++)
        {
            var (_, width, height) = Clamp(tiles[i]);
            for (int cell = 0; ; cell++)
            {
                var (row, column) = Math.DivRem(cell, Columns);
                if (column + width > Columns || !Area(row, column, width, height).All(c => Free(c.Row, c.Column)))
                    continue;
                Take(slots[i] = new(column, row, width, height));
                break;
            }
        }
        return slots;

        void Take(CardSlot slot)
        {
            while (rows.Count < slot.Row + slot.Height)
                rows.Add(new bool[Columns]);
            foreach (var (row, column) in Area(slot.Row, slot.Column, slot.Width, slot.Height))
                rows[row][column] = true;
        }
    }

    /// <summary>
    /// Görünmeyen kartların yerini kapatır: yanındaki, yoksa üstündeki veya altındaki kart oraya uzar, bütünüyle boşalan satır kalkar.
    /// Kartların sırası ve sütunu değişmez; kullanıcının bıraktığı boşluk da durur.
    /// </summary>
    /// <param name="missing">Sıradaki kart görünmüyor mu?</param>
    public static CardSlot[] Close(IReadOnlyList<CardSlot> placed, Func<int, bool> missing)
    {
        CardSlot[] slots = [.. placed];
        int[] shown = [.. Enumerable.Range(0, slots.Length).Where(i => !missing(i))];
        var left = Enumerable.Range(0, slots.Length).Except(shown).SelectMany(i => Cells(slots[i])).ToHashSet();
        int rows = RowsOf(slots);
        bool Grow(Func<CardSlot, CardSlot> grown)
        {
            bool any = false;
            foreach (int i in shown)
            {
                var next = grown(slots[i]);
                if (next.Height > MaxHeight || !Cells(next).Except(Cells(slots[i])).All(left.Contains))
                    continue;
                left.ExceptWith(Cells(slots[i] = next));
                any = true;
            }
            return any;
        }
        // Önce yana: satırlar boylarını korusun.
        while (Grow(s => s with { Width = s.Width + 1 }) || Grow(s => s with { Column = s.Column - 1, Width = s.Width + 1 }))
        {
        }
        // Bütün satır boşaldıysa kart oraya uzamaz, satır kalkar.
        int[] empty = [.. Enumerable.Range(0, rows).Where(r => shown.All(i => r < slots[i].Row || r >= slots[i].Row + slots[i].Height))];
        left.RemoveWhere(c => empty.Contains(c.Row));
        while (Grow(s => s with { Height = s.Height + 1 }) || Grow(s => s with { Row = s.Row - 1, Height = s.Height + 1 }))
        {
        }
        return [.. slots.Select(s => s with { Row = s.Row - empty.Count(r => r < s.Row) })];
    }

    private static IEnumerable<(int Row, int Column)> Cells(CardSlot slot) => Area(slot.Row, slot.Column, slot.Width, slot.Height);

    private static IEnumerable<(int Row, int Column)> Area(int row, int column, int width, int height) =>
        Enumerable.Range(row, height).SelectMany(_ => Enumerable.Range(column, width), (r, c) => (r, c));

    public static int RowsOf(IEnumerable<CardSlot> slots) => slots.Select(s => s.Row + s.Height).DefaultIfEmpty().Max();
}

/// <summary>Kullanıcının ana ekranları. Hiç dokunulmadıysa boştur ve ada kendi ana ekranını kurar.</summary>
/// <param name="Shared">Bütün ana ekranlarda duran sayfalar; boyları her yerde aynıdır, yerleri ayrıdır.</param>
public sealed record HomeScreens(IReadOnlyList<HomeLayout> Layouts, IReadOnlyList<ContentKey> Shared)
{
    public static HomeScreens Default { get; } = new([], []);

    /// <summary>Düzenlemeye başlarken: adanın kendi kurduğu ana ekranın aynısı.</summary>
    /// <param name="music">Şarkı yokken yerinde saat durur.</param>
    public static HomeScreens Start(ContentKey music, ContentKey volume, ContentKey battery) =>
        new([new("1", null, HomeLayout.DefaultGlyph, [new(music, 4, 1), new(volume, 2, 1), new(battery, 2, 1), new(HomeLayout.LyricsCard, 4, 1)])], []);

    public HomeLayout? Find(string? id) => Layouts.FirstOrDefault(l => l.Id == id);

    public bool IsShared(ContentKey page) => Shared.Contains(page);

    /// <param name="copyOf">Verilmezse yalnızca ortak kartlarla başlar.</param>
    /// <returns>Yeni ana ekranın kimliğiyle birlikte.</returns>
    public (HomeScreens Screens, string Id) Add(string? copyOf = null)
    {
        string id = $"{Layouts.Select(l => int.TryParse(l.Id, out int n) ? n : 0).DefaultIfEmpty().Max() + 1}";
        HomeTile[] tiles = [.. (Find(copyOf)?.Tiles ?? Layouts.SelectMany(l => l.Tiles).Where(t => IsShared(t.Page)).DistinctBy(t => t.Page))];
        string glyph = HomeLayout.Glyphs.FirstOrDefault(g => Layouts.All(l => l.Glyph != g)) ?? HomeLayout.DefaultGlyph;
        return (this with { Layouts = [.. Layouts, new(id, null, glyph, tiles)] }, id);
    }

    /// <summary>Son ana ekran silinemez.</summary>
    public HomeScreens Remove(string id) => Layouts.Count < 2 ? this : this with { Layouts = [.. Layouts.Where(l => l.Id != id)] };

    public HomeScreens Describe(string id, string? name, string glyph) =>
        Change(id, l => l with { Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim() is { Length: > HomeLayout.MaxName } text ? text[..HomeLayout.MaxName] : name.Trim(), Glyph = glyph });

    public HomeScreens AddTile(string id, HomeTile tile) =>
        Change(id, l => l.Tiles.Any(t => t.Page == tile.Page) ? l : l with { Tiles = [.. l.Tiles, HomeLayout.Clamp(tile)] });

    /// <summary>Yalnızca bu ana ekrandan kaldırır; ortaksa ötekilerde kalır ama artık ortak değildir.</summary>
    public HomeScreens RemoveTile(string id, ContentKey page) =>
        Change(id, l => l with { Tiles = [.. l.Tiles.Where(t => t.Page != page)] }) with { Shared = [.. Shared.Where(k => k != page)] };

    public HomeScreens MoveTile(string id, ContentKey page, int index) => Change(id, l =>
    {
        var tiles = l.Tiles.ToList();
        if (tiles.Find(t => t.Page == page) is not { } tile)
            return l;
        tiles.Remove(tile);
        tiles.Insert(Math.Clamp(index, 0, tiles.Count), tile);
        return l with { Tiles = tiles };
    });

    /// <summary>Ortak kartın boyu bütün ana ekranlarda değişir.</summary>
    public HomeScreens Resize(string id, ContentKey page, int width, int height) => this with
    {
        Layouts = [.. Layouts.Select(l => l.Id != id && !IsShared(page) ? l
            : l with { Tiles = [.. l.Tiles.Select(t => t.Page == page ? HomeLayout.Clamp(t with { Width = width, Height = height }) : t)] })],
    };

    /// <summary>Kartı bütün ana ekranlara koyar; vazgeçilince hepsinde kalır, artık ayrı ayrı değişir.</summary>
    public HomeScreens Share(string id, ContentKey page, bool shared)
    {
        if (shared == IsShared(page) || Find(id)?.Tiles.FirstOrDefault(t => t.Page == page) is not { } tile)
            return this;
        if (!shared)
            return this with { Shared = [.. Shared.Where(k => k != page)] };
        var next = this with { Shared = [.. Shared, page] };
        foreach (var layout in Layouts)
            next = next.AddTile(layout.Id, tile);
        return next.Resize(id, page, tile.Width, tile.Height);
    }

    private HomeScreens Change(string id, Func<HomeLayout, HomeLayout> change) => this with { Layouts = [.. Layouts.Select(l => l.Id == id ? change(l) : l)] };
}
