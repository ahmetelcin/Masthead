using Masthead.Core.Plugins;

namespace Masthead.Core.Store;

/// <summary>
/// Mağazadan gelenleri eklenti klasörüne koyar ve kaldırır. Çalışan eklentinin dosyaları kilitlidir: güncelleme ve kaldırma
/// ara klasörde bekler, ada açılırken eklentilerden önce uygulanır.
/// </summary>
/// <param name="root">Eklentilerin klasörü.</param>
/// <param name="waiting">Aynı diskte, bekleyenlerin klasörü.</param>
public sealed class PluginFolder(string root, string waiting)
{
    private const string New = "new", Gone = "remove";

    /// <returns>Kurulan hâlin özeti ve hemen kullanılıp kullanılamayacağı.</returns>
    /// <inheritdoc cref="PluginPackage.Unpack"/>
    public (string Hash, bool Ready) Install(Stream package, StoreEntry entry)
    {
        string next = Path.Combine(waiting, New, entry.Id), place = Path.Combine(root, entry.Id);
        string hash = PluginPackage.Unpack(package, entry, next);
        if (File.Exists(Marker(entry.Id)))
            File.Delete(Marker(entry.Id));
        if (Directory.Exists(place))
            return (hash, false);
        Directory.CreateDirectory(root);
        Directory.Move(next, place);
        return (hash, true);
    }

    /// <returns>Hemen silindi; <c>false</c> ise ada yeniden açılınca silinir.</returns>
    /// <exception cref="IOException"/>
    /// <exception cref="UnauthorizedAccessException"/>
    public bool Remove(string id)
    {
        Check(id);
        PluginPackage.Delete(Path.Combine(waiting, New, id));
        string place = Path.Combine(root, id);
        if (!Directory.Exists(place))
            return true;
        Directory.CreateDirectory(Path.Combine(waiting, Gone));
        File.WriteAllBytes(Marker(id), []);
        return TryRemove(id);
    }

    /// <summary>Kaldırılmayı veya güncellenmeyi bekliyor.</summary>
    public bool IsWaiting(string id) => PluginManifest.IsId(id) && (File.Exists(Marker(id)) || Directory.Exists(Path.Combine(waiting, New, id)));

    /// <summary>Ada açılırken, eklentiler okunmadan önce çağrılır.</summary>
    /// <param name="installed"><see cref="Install"/>'un verdiği özetler. Beklerken değişen dosya kurulmaz.</param>
    /// <returns>Güncellenen eklentiler.</returns>
    public IReadOnlyList<string> Apply(IReadOnlyDictionary<string, string> installed, Action<string> log)
    {
        var updated = new List<string>();
        foreach (string id in Names(Path.Combine(waiting, Gone), Directory.EnumerateFiles))
        {
            if (!TryRemove(id))
                log($"{id} couldn't be removed yet");
        }
        foreach (string id in Names(Path.Combine(waiting, New), Directory.EnumerateDirectories))
        {
            if (Update(id, installed.GetValueOrDefault(id), log))
                updated.Add(id);
        }
        return updated;
    }

    /// <summary>Yalnızca bu eklentinin bekleyen güncellemesini uygular; öbürlerininki beklemeye devam eder.</summary>
    /// <param name="hash"><see cref="Install"/>'un verdiği özet.</param>
    /// <returns>Güncellendi; <c>false</c> ise dosyaları kilitlidir, ada yeniden açılınca güncellenir.</returns>
    public bool Update(string id, string? hash, Action<string> log)
    {
        Check(id);
        string next = Path.Combine(waiting, New, id), place = Path.Combine(root, id), old = Path.Combine(waiting, id + ".old");
        bool updated = false;
        try
        {
            string found;
            using (var files = new PluginFiles(next))
                found = files.Hash;
            if (found != hash)
            {
                log($"{id} changed while waiting, so its update was dropped");
                PluginPackage.Delete(next);
                return false;
            }
            PluginPackage.Delete(old);
            Directory.CreateDirectory(root);
            if (Directory.Exists(place))
                Directory.Move(place, old);
            try
            {
                Directory.Move(next, place);
            }
            catch when (Directory.Exists(old))
            {
                Directory.Move(old, place); // Eskisi çalışmaya devam etsin.
                throw;
            }
            updated = true;
            PluginPackage.Delete(old);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"{id} couldn't be updated yet: {e.GetType().Name}");
        }
        return updated;
    }

    private bool TryRemove(string id)
    {
        string place = Path.Combine(root, id), old = Path.Combine(waiting, id + ".old");
        try
        {
            PluginPackage.Delete(old);
            // Önce tek hamlede taşınır: kilitli bir dosya yüzünden yarısı silinmiş eklenti kalmasın.
            if (Directory.Exists(place))
                Directory.Move(place, old);
            if (File.Exists(Marker(id)))
                File.Delete(Marker(id));
            PluginPackage.Delete(old);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return !Directory.Exists(place);
        }
    }

    private static string[] Names(string folder, Func<string, IEnumerable<string>> list) =>
        Directory.Exists(folder) ? [.. list(folder).Select(f => Path.GetFileName(f)!).Where(PluginManifest.IsId)] : [];

    private string Marker(string id)
    {
        Check(id);
        return Path.Combine(waiting, Gone, id);
    }

    private static void Check(string id)
    {
        if (!PluginManifest.IsId(id))
            throw new ArgumentException("Not a plugin id", nameof(id));
    }
}
