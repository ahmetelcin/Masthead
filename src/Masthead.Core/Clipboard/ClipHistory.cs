namespace Masthead.Core.Clipboard;

/// <summary>Kopyalanan resim.</summary>
/// <param name="Thumb">Adada görünen küçük hâli.</param>
public sealed record ClipImage(byte[] Png, byte[] Thumb, int Width, int Height);

/// <summary>Kopyalanan tek şey; ya yazı ya resim.</summary>
public sealed record Clip(int Id, DateTimeOffset At, string? Text = null, ClipImage? Image = null, bool Pinned = false)
{
    public long Bytes => (Text?.Length ?? 0) * 2L + (Image?.Png.Length ?? 0);
}

/// <summary>Son kopyalananlar. Yalnızca bellekte durur, hiçbir yere yazılmaz.</summary>
public sealed class ClipHistory
{
    public const int MaxItems = 20, MaxTextLength = 200_000, MaxImageBytes = 8 * 1024 * 1024;
    public const long MaxBytes = 32L * 1024 * 1024;

    private readonly List<Clip> _items = [];
    private int _lastId;

    /// <summary>Sabitler önde, sonra en yeniler.</summary>
    public IReadOnlyList<Clip> Items => [.. _items.OrderByDescending(c => c.Pinned).ThenByDescending(c => c.At)];

    public Clip? Find(int? id) => _items.Find(c => c.Id == id);

    /// <returns>Boş veya çok büyükse <c>false</c>.</returns>
    public bool Add(string text, DateTimeOffset now) => !string.IsNullOrWhiteSpace(text) && text.Length <= MaxTextLength
        && Add(new Clip(0, now, Text: text), c => c.Text == text);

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
            return true;
        }
        _items.Add(clip with { Id = ++_lastId });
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

    /// <summary>Verilen andan eskileri siler; sabitlenenler kalır.</summary>
    /// <returns>Silinen varsa <c>true</c>.</returns>
    public bool Expire(DateTimeOffset before) => _items.RemoveAll(c => !c.Pinned && c.At < before) > 0;

    /// <summary>Sabitlenenler kalır.</summary>
    public void Clear() => _items.RemoveAll(c => !c.Pinned);
}
