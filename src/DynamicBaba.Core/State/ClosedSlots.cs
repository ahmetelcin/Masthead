using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.State;

/// <summary>Kapalı adanın sol, orta ve sağ bölümünde ne duracağı.</summary>
public sealed record ClosedLayout(ClosedSlot Left, ClosedSlot Center, ClosedSlot Right)
{
    public IEnumerable<ClosedSlot> All => [Left, Center, Right];
}

/// <param name="Idle">Hiçbir etkinlik yokken.</param>
/// <param name="Music">Ana içerik müzikken.</param>
public sealed record ClosedLayouts(ClosedLayout Idle, ClosedLayout Music)
{
    public static ClosedLayouts Default { get; } = new(
        new ClosedLayout(ClosedSlot.Laptop, ClosedSlot.Time, ClosedSlot.Earbuds),
        new ClosedLayout(ClosedSlot.Cover, ClosedSlot.Title, ClosedSlot.Bars));

    public bool Contains(ClosedSlot slot) => Idle.All.Contains(slot) || Music.All.Contains(slot);
}

/// <summary>Bir bölümün o anki görünümü.</summary>
/// <param name="Playing">Müzik çubukları hareket ediyor.</param>
public sealed record SlotFace(ClosedSlot Slot, string? Text = null, IslandIcon? Icon = null, bool Playing = false);

/// <summary>Bölümlere ayrılmış hap. Bilgisi olmayan bölüm <c>null</c>'dır, yer kaplamaz.</summary>
public sealed record ClosedFace(SlotFace? Left, SlotFace? Center, SlotFace? Right);

public static class ClosedSlots
{
    /// <summary>Bir şarkı çalmadan anlamı olmayan bölümler.</summary>
    public static bool NeedsMusic(ClosedSlot slot) => slot is ClosedSlot.Cover or ClosedSlot.Title or ClosedSlot.Bars;

    public static string Name(ClosedSlot slot) => slot switch
    {
        ClosedSlot.Time => "Saat",
        ClosedSlot.Date => "Tarih",
        ClosedSlot.Laptop => "Laptop pili",
        ClosedSlot.Earbuds => "Kulaklık pili",
        ClosedSlot.Volume => "Ses",
        ClosedSlot.Mode => "Güç modu",
        ClosedSlot.Cpu => "İşlemci ısısı",
        ClosedSlot.Timer => "Zamanlayıcı",
        ClosedSlot.Event => "Sıradaki etkinlik",
        ClosedSlot.Weather => "Hava",
        ClosedSlot.Cover => "Kapak",
        ClosedSlot.Title => "Şarkı adı",
        ClosedSlot.Bars => "Müzik çubukları",
        _ => "Boş",
    };

    /// <param name="song">Çalan veya duraklatılmış müzik; yoksa <c>null</c>.</param>
    public static ClosedFace Build(ClosedLayout layout, IReadOnlyList<ContentEntry> contents, IslandContent? song)
    {
        SlotFace? Face(ClosedSlot slot) => slot switch
        {
            ClosedSlot.Empty => null,
            _ when NeedsMusic(slot) => song is null ? null : Song(slot, song),
            _ => contents.SelectMany(c => c.Content.Facts ?? []).FirstOrDefault(f => f.Slot == slot) is { } fact
                ? new SlotFace(slot, fact.Text, fact.Icon) : null,
        };
        return new ClosedFace(Face(layout.Left), Face(layout.Center), Face(layout.Right));
    }

    /// <summary>Özet sayfasında saatin yanındaki satırlar.</summary>
    public static IslandRow[] Summary(IReadOnlyList<ContentEntry> contents) =>
        [.. contents.SelectMany(c => c.Content.Facts ?? [])
            .Where(f => f.Slot is not (ClosedSlot.Time or ClosedSlot.Date))
            .DistinctBy(f => f.Slot).OrderBy(f => f.Slot)
            .Select(f => new IslandRow(f.Slot.ToString(), Name(f.Slot), f.Text, Icon: f.Icon))];

    /// <summary>Bildirimin yanında kalan küçük müzik hapı.</summary>
    public static ClosedFace Mini(IslandContent song) => new(Song(ClosedSlot.Cover, song), null, Song(ClosedSlot.Bars, song));

    private static SlotFace Song(ClosedSlot slot, IslandContent song) => slot switch
    {
        ClosedSlot.Cover => new SlotFace(slot, Icon: song.Icon),
        ClosedSlot.Title => new SlotFace(slot, song.Title),
        // Çubukların rengi kapaktan gelir.
        _ => new SlotFace(slot, Icon: song.Icon, Playing: song.Playing),
    };
}
