namespace Masthead.Core.Clipboard;

/// <summary>Kopyalanan resim.</summary>
/// <param name="Thumb">Adada görünen küçük hâli.</param>
public sealed record ClipImage(byte[] Png, byte[] Thumb, int Width, int Height);

/// <summary>Kopyalanan tek şey; ya yazı ya resim.</summary>
public sealed record Clip(int Id, DateTimeOffset At, string? Text = null, ClipImage? Image = null, bool Pinned = false)
{
    /// <summary>Şifreye benziyor: içeriği gizli durur ve <see cref="ClipHistory.SuspectTime"/> sonra silinir.</summary>
    public bool Suspect { get; init; }

    /// <summary>Kullanıcı şüpheli kopya için "Tut" dedi.</summary>
    public bool Kept { get; init; }

    public long Bytes => (Text?.Length ?? 0) * 2L + (Image?.Png.Length ?? 0);
}

/// <summary>Son kopyalananlar. Yalnızca bellekte durur, hiçbir yere yazılmaz.</summary>
public sealed class ClipHistory
{
    public const int MaxItems = 20, MaxTextLength = 200_000, MaxImageBytes = 8 * 1024 * 1024;
    public const long MaxBytes = 32L * 1024 * 1024;

    private readonly List<Clip> _items = [];
    /// <summary>Şüpheli kopyanın ömrü.</summary>
    public static readonly TimeSpan SuspectTime = TimeSpan.FromSeconds(30);

    /// <summary>Şifre yöneticileri panoyu bu süre içinde boşaltır; boşalırsa kopya geçmişten de silinir.</summary>
    public static readonly TimeSpan ClearTime = TimeSpan.FromMinutes(2);

    private int _lastId;
    /// <summary>Panoda duran kopya.</summary>
    private (int Id, DateTimeOffset At)? _current;

    /// <summary>Sabitler önde, sonra en yeniler.</summary>
    public IReadOnlyList<Clip> Items => [.. _items.OrderByDescending(c => c.Pinned).ThenByDescending(c => c.At)];

    public Clip? Find(int? id) => _items.Find(c => c.Id == id);

    /// <returns>Boş veya çok büyükse <c>false</c>.</returns>
    public bool Add(string text, DateTimeOffset now, bool suspect = false) => !string.IsNullOrWhiteSpace(text) && text.Length <= MaxTextLength
        && Add(new Clip(0, now, Text: text) { Suspect = suspect }, c => c.Text == text);

    /// <inheritdoc cref="Add(string, DateTimeOffset)"/>
    public bool Add(ClipImage image, DateTimeOffset now) => image.Png.Length is > 0 and <= MaxImageBytes
        && Add(new Clip(0, now, Image: image), c => c.Image?.Png.AsSpan().SequenceEqual(image.Png) == true);

    /// <summary>Aynısı yeniden kopyalanınca ikinci kez yazılmaz, öne geçer.</summary>
    private bool Add(Clip clip, Predicate<Clip> same)
    {
        int old = _items.FindIndex(same);
        if (old >= 0)
        {
            _items[old] = _items[old] with { At = clip.At };
            _current = (_items[old].Id, clip.At);
            return true;
        }
        _items.Add(clip with { Id = ++_lastId });
        _current = (_lastId, clip.At);
        while (_items.Count > MaxItems || _items.Sum(c => c.Bytes) > MaxBytes)
        {
            // Sabitler kullanıcı kaldırana kadar durur.
            if (_items.Where(c => !c.Pinned).MinBy(c => c.At) is not { } oldest)
                break;
            _items.Remove(oldest);
        }
        return true;
    }

    public void TogglePin(int id)
    {
        int at = _items.FindIndex(c => c.Id == id);
        if (at >= 0)
            _items[at] = _items[at] with { Pinned = !_items[at].Pinned };
    }

    public void Remove(int id) => _items.RemoveAll(c => c.Id == id);

    /// <summary>Şüpheli kopyayı açar; artık ötekiler gibi durur.</summary>
    public void Keep(int id)
    {
        int at = _items.FindIndex(c => c.Id == id);
        if (at >= 0)
            _items[at] = _items[at] with { Suspect = false, Kept = true };
    }

    /// <summary>Süresi dolanları siler; sabitlenenler kalır.</summary>
    /// <param name="lifetime"><c>null</c> ise yalnızca şüpheliler silinir.</param>
    /// <returns>Silinen varsa <c>true</c>.</returns>
    public bool Expire(DateTimeOffset now, TimeSpan? lifetime) => _items.RemoveAll(c => End(c, lifetime) <= now) > 0;

    /// <returns>Sıradaki kopyanın süresinin dolacağı an.</returns>
    public DateTimeOffset? NextEnd(TimeSpan? lifetime) => _items.Min(c => End(c, lifetime));

    private static DateTimeOffset? End(Clip clip, TimeSpan? lifetime) => clip.Pinned ? null
        : clip.Suspect && !(lifetime < SuspectTime) ? clip.At + SuspectTime : clip.At + lifetime;

    /// <summary>Pano boşaltıldı: yeni kopya geçmişten de çıkar. Sabitlenen ve tutulan kalır.</summary>
    /// <returns>Silinen varsa <c>true</c>.</returns>
    public bool Cleared(DateTimeOffset now)
    {
        var current = _current;
        _current = null;
        return current is var (id, at) && now - at <= ClearTime && _items.RemoveAll(c => c.Id == id && !c.Pinned && !c.Kept) > 0;
    }

    /// <summary>Panoda artık geçmişe girmeyen bir şey var; o boşaltılınca önceki kopya silinmesin.</summary>
    public void Leave() => _current = null;

    public void ClearAll() => _items.Clear();

    /// <summary>Sabitlenenler kalır.</summary>
    public void Clear() => _items.RemoveAll(c => !c.Pinned);
}
