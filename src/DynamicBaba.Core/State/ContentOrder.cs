using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.State;

/// <summary>
/// İçeriklerin adaya ait sırası: ilk sıradaki ana hapta, ikincisi küçük hapta durur.
/// Yayınlanma zamanı sonucu etkilemez. Sırası bilinmeyenler sona, kimliğe göre dizilir.
/// </summary>
public sealed class ContentOrder(IEnumerable<ContentKey> initial)
{
    private readonly List<ContentKey> _order = initial.Distinct().ToList();

    /// <summary>Bilinen sıra; o an yayında olmayan içerikleri de içerir.</summary>
    public IReadOnlyList<ContentKey> Known => _order;

    public ContentKey[] Sort(IEnumerable<ContentKey> keys) =>
        keys.OrderBy(k => _order.IndexOf(k) is >= 0 and var i ? i : int.MaxValue)
            .ThenBy(k => k.ModuleId, StringComparer.Ordinal)
            .ThenBy(k => k.ContentId, StringComparer.Ordinal)
            .ToArray();

    /// <summary>Görünen içerikler arasında <paramref name="key"/> öğesini verilen sıraya taşır.</summary>
    public void Move(IEnumerable<ContentKey> visible, ContentKey key, int index)
    {
        var sorted = Sort(visible).ToList();
        if (!sorted.Remove(key))
            return;

        // Kullanıcı bu dizilişi görerek taşıdı; görünenlerin hepsinin yeri artık bilinmeli.
        foreach (var other in sorted.Where(k => !_order.Contains(k)))
            _order.Add(other);

        _order.Remove(key);
        index = Math.Clamp(index, 0, sorted.Count);
        int at = index < sorted.Count ? _order.IndexOf(sorted[index])
            : sorted.Count > 0 ? _order.IndexOf(sorted[^1]) + 1
            : 0;
        _order.Insert(at, key);
    }
}
