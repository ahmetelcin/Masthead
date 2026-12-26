namespace Masthead.Core.Privacy;

/// <param name="Default">Windows'un varsayılan mikrofonu.</param>
public sealed record Mic(string Id, bool Muted, bool Default = false);

/// <summary>
/// Bütün mikrofonları birlikte susturur. Yalnızca kendi susturduklarını geri açar; kullanıcının önceden
/// susturduğu aygıt öyle kalır.
/// </summary>
/// <param name="held">Adanın susturdukları.</param>
/// <param name="owed">Açılması gereken ama o sırada takılı olmayanlar.</param>
public sealed class MicMute(IEnumerable<string> held, IEnumerable<string> owed)
{
    private readonly HashSet<string> _held = new(held, StringComparer.Ordinal), _owed = new(owed, StringComparer.Ordinal);

    public IReadOnlyCollection<string> Held => _held;
    public IReadOnlyCollection<string> Owed => _owed;

    public static bool IsMuted(IReadOnlyList<Mic> mics) => mics.Any(m => m.Default) && mics.Where(m => m.Default).All(m => m.Muted);

    /// <returns>Değişmesi gereken aygıtlar ve yeni durumları.</returns>
    public IReadOnlyDictionary<string, bool> Set(bool mute, IReadOnlyList<Mic> mics)
    {
        var changes = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (mute)
        {
            foreach (var mic in mics.Where(m => !m.Muted))
            {
                changes[mic.Id] = true;
                _held.Add(mic.Id);
                _owed.Remove(mic.Id);
            }
            return changes;
        }
        foreach (var mic in mics.Where(m => m.Muted && (m.Default || _held.Contains(m.Id))))
            changes[mic.Id] = false;
        _owed.UnionWith(_held.Except(mics.Select(m => m.Id)));
        _held.Clear();
        return changes;
    }

    /// <summary>Uygulama kaldırılırken: yalnızca adanın susturdukları açılır.</summary>
    /// <inheritdoc cref="Set"/>
    public IReadOnlyDictionary<string, bool> Release(IReadOnlyList<Mic> mics)
    {
        var changes = mics.Where(m => m.Muted && (_held.Contains(m.Id) || _owed.Contains(m.Id))).ToDictionary(m => m.Id, _ => false, StringComparer.Ordinal);
        _held.Clear();
        _owed.Clear();
        return changes;
    }

    /// <summary>Düzenli çağrılır: takılan mikrofonu da susturur, dışarıdan açılana uyar.</summary>
    /// <inheritdoc cref="Set"/>
    public IReadOnlyDictionary<string, bool> Step(IReadOnlyList<Mic> mics)
    {
        if (mics.Any(m => !m.Muted && _held.Contains(m.Id)))
            return Set(false, mics); // Kullanıcı Windows'tan açtı.
        var changes = new Dictionary<string, bool>(_held.Count > 0 ? Set(true, mics) : new Dictionary<string, bool>(), StringComparer.Ordinal);
        foreach (var mic in mics.Where(m => _owed.Contains(m.Id)))
        {
            _owed.Remove(mic.Id);
            if (mic.Muted)
                changes[mic.Id] = false;
        }
        return changes;
    }
}
