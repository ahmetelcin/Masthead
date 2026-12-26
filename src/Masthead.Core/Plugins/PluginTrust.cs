namespace Masthead.Core.Plugins;

/// <summary>
/// Kullanıcının açtığı eklentilerin dosya özetleri. Dosyası sonradan değişen eklenti, kullanıcı yeniden onaylayana kadar
/// çalışmaz. Her thread'den kullanılabilir.
/// </summary>
public sealed class PluginTrust
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, string> _approved = new(StringComparer.Ordinal);
    private readonly HashSet<string> _next = new(StringComparer.Ordinal), _changed = new(StringComparer.Ordinal);

    /// <param name="approved">Kayıtlı özetler; bu özellikten önceki ayarlarda <c>null</c>.</param>
    /// <param name="enabled">Özet yokken açık olanlar; bir kez o anki hâlleriyle onaylı sayılırlar.</param>
    public PluginTrust(IReadOnlyDictionary<string, string>? approved, IEnumerable<string> enabled)
    {
        foreach (var (id, hash) in approved ?? new Dictionary<string, string>())
            _approved[id] = hash;
        if (approved is null)
            _next.UnionWith(enabled);
    }

    public IReadOnlyDictionary<string, string> Approved
    {
        get
        {
            lock (_gate)
                return new SortedDictionary<string, string>(_approved, StringComparer.Ordinal);
        }
    }

    /// <summary>Yeni bir özet onaylandı; kaydedilmeli.</summary>
    public event Action? Changed;

    /// <summary>Bu kimlikli eklentinin dosyaları değişmiş, çalıştırılmadı.</summary>
    public event Action<string>? Refused;

    /// <summary>
    /// Kullanıcı eklentiyi açtı. İlk kez açıyorsa veya değiştiğini öğrendiyse onay sayılır; kapalıyken değişmişse önce bunu öğrenir.
    /// </summary>
    public void Approve(string id)
    {
        lock (_gate)
        {
            if (!_approved.ContainsKey(id) || _changed.Contains(id))
                _next.Add(id);
        }
    }

    /// <summary>Mağazadan, imzası doğrulanarak kurulan hâl; kullanıcı kurarken onayladı.</summary>
    public void Approve(string id, string hash)
    {
        lock (_gate)
        {
            _approved[id] = hash;
            _next.Remove(id);
            _changed.Remove(id);
        }
        Changed?.Invoke();
    }

    /// <summary>Kaldırılan eklenti yeniden kurulursa yeniden sorulur.</summary>
    public void Forget(string id)
    {
        lock (_gate)
        {
            if (!_approved.Remove(id))
                return;
        }
        Changed?.Invoke();
    }

    /// <returns>Eklenti çalışabilir.</returns>
    internal bool Check(string id, string hash)
    {
        bool saved = false, trusted;
        lock (_gate)
        {
            trusted = _approved.GetValueOrDefault(id) == hash;
            if (!trusted && _next.Contains(id))
            {
                _approved[id] = hash;
                trusted = saved = true;
            }
            _next.Remove(id);
            if (trusted)
                _changed.Remove(id);
            else
                _changed.Add(id);
        }
        if (saved)
            Changed?.Invoke();
        if (!trusted)
            Refused?.Invoke(id);
        return trusted;
    }
}
