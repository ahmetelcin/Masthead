using Masthead.Core.Content;

namespace Masthead.Core.State;

/// <summary>
/// İçeriklerin adaya ait sırası. Yayınlanma zamanı sonucu etkilemez. Sırası bilinmeyenler
/// sona, verilen önceliğe ve kimliğe göre dizilir.
/// </summary>
public sealed class ContentOrder(IEnumerable<ContentKey> initial)
{
    private readonly List<ContentKey> _order = initial.Distinct().ToList();

    /// <summary>Bilinen sıra; o an yayında olmayan içerikleri de içerir.</summary>
    public IReadOnlyList<ContentKey> Known => _order;

    /// <summary>Yeri bilinmeyenler sona eklenir.</summary>
    public void Add(IEnumerable<ContentKey> keys) => _order.AddRange(keys.Except(_order).ToArray());

    /// <param name="rank">Sırası bilinmeyenler arasında küçük olan önce gelir.</param>
    public ContentKey[] Sort(IEnumerable<ContentKey> keys, Func<ContentKey, int>? rank = null) =>
        keys.OrderBy(k => _order.IndexOf(k) is >= 0 and var i ? i : int.MaxValue)
            .ThenBy(k => rank?.Invoke(k) ?? 0)
            .ThenBy(k => k.ModuleId, StringComparer.Ordinal)
            .ThenBy(k => k.ContentId, StringComparer.Ordinal)
            .ToArray();

    /// <summary>Görünen içerikler arasında <paramref name="key"/> öğesini verilen sıraya taşır.</summary>
    /// <param name="visible">Görünenler, kullanıcının gördüğü sırayla.</param>
    public void Move(IEnumerable<ContentKey> visible, ContentKey key, int index)
    {
        var sorted = visible.ToList();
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
