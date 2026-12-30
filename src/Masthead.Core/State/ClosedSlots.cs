using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.State;

/// <summary>Bir bölümün seçilenleri, sırasıyla. O an bilgisi olmayanın yerine sıradaki gelir.</summary>
public sealed class SlotChoice : IEquatable<SlotChoice>
{
    /// <summary>Hap çok uzamasın.</summary>
    public const int MaxTogether = 3;

    /// <param name="together">Aynı anda en çok kaçının yan yana duracağı.</param>
    public SlotChoice(IEnumerable<ClosedSlot> slots, int together = 1)
    {
        Slots = [.. slots.Where(s => s != ClosedSlot.Empty).Distinct()];
        Together = Math.Clamp(together, 1, Math.Clamp(Slots.Count, 1, MaxTogether));
    }

    /// <summary>Boşsa bölüm hiç görünmez.</summary>
    public IReadOnlyList<ClosedSlot> Slots { get; }

    public int Together { get; }

    /// <summary>Asıl seçim.</summary>
    public ClosedSlot First => Slots.Count > 0 ? Slots[0] : ClosedSlot.Empty;

    /// <summary>Asılın bilgisi yokken veya yanında görünecekler.</summary>
    public IEnumerable<ClosedSlot> More => Slots.Skip(1);

    /// <summary>Asıl değişir, yedekler kalır; boş seçilirse onlar da gider.</summary>
    public SlotChoice WithFirst(ClosedSlot slot) => slot == ClosedSlot.Empty ? slot : new SlotChoice([slot, .. More], Together);

    /// <summary>Yedeği sona ekler veya çıkarır.</summary>
    public SlotChoice Toggle(ClosedSlot slot) => slot == First ? this : new(Slots.Contains(slot) ? Slots.Where(s => s != slot) : [.. Slots, slot], Together);

    public SlotChoice WithTogether(int count) => new(Slots, count);

    public static implicit operator SlotChoice(ClosedSlot slot) => new([slot]);

    public bool Equals(SlotChoice? other) => other is not null && Together == other.Together && Slots.SequenceEqual(other.Slots);

    public override bool Equals(object? obj) => Equals(obj as SlotChoice);

    public override int GetHashCode() => Slots.Aggregate(Together, HashCode.Combine);
}

/// <summary>Kapalı adanın sol, orta ve sağ bölümünde ne duracağı.</summary>
public sealed record ClosedLayout(SlotChoice Left, SlotChoice Center, SlotChoice Right)
{
    public IReadOnlyList<SlotChoice> Parts => [Left, Center, Right];

    public IEnumerable<ClosedSlot> All => Parts.SelectMany(p => p.Slots);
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
public sealed record SlotFace(ClosedSlot Slot, string? Text = null, IslandIcon? Icon = null, bool Playing = false)
{
    /// <summary>Aynı bölümde sağında duran.</summary>
    public SlotFace? Next { get; init; }

    /// <summary>Kendisi ve sağındakiler.</summary>
    public IEnumerable<SlotFace> Row()
    {
        for (var face = this; face is not null; face = face.Next)
            yield return face;
    }
}

/// <summary>Bölümlere ayrılmış hap. Bilgisi olmayan bölüm <c>null</c>'dır, yer kaplamaz.</summary>
public sealed record ClosedFace(SlotFace? Left, SlotFace? Center, SlotFace? Right);

public static class ClosedSlots
{
    /// <summary>Bir şarkı çalmadan anlamı olmayan bölümler.</summary>
    public static bool NeedsMusic(ClosedSlot slot) => slot is ClosedSlot.Cover or ClosedSlot.Title or ClosedSlot.Bars;

    public static string Name(ClosedSlot slot) => Texts.Get($"slot.{slot}");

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
        // Asıl seçimler her zaman görünür; yedek, başka bir bölümde zaten görünen bilgiyi tekrarlamaz.
        var shown = layout.Parts.Select(p => p.First).Where(s => Face(s) is not null).ToHashSet();
        SlotFace? Part(SlotChoice choice)
        {
            var faces = choice.Slots.Where((s, i) => i == 0 || !shown.Contains(s)).Select(Face).OfType<SlotFace>().Take(choice.Together).ToList();
            shown.UnionWith(faces.Select(f => f.Slot));
            return faces.AsEnumerable().Reverse().Aggregate((SlotFace?)null, (next, face) => face with { Next = next });
        }
        return new ClosedFace(Part(layout.Left), Part(layout.Center), Part(layout.Right));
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
