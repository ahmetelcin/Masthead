using System.IO;
using System.Net.Http;
using System.Text;
using Masthead.App.Logging;
using Masthead.App.Updates;
using Masthead.Core.Languages;
using Masthead.Core.Plugins;
using Masthead.Core.Store;

namespace Masthead.App.Store;

/// <summary>
/// Eklenti mağazası. İmzalı liste ve paketler GitHub'dadır: puan sunucusu kapalıyken de çalışır. Yalnızca kullanıcı mağazayı
/// açınca bağlanır. Yalnızca arayüz thread'inden kullanılır.
/// </summary>
internal sealed class PluginStore
{
    private static readonly TimeSpan ListTime = TimeSpan.FromSeconds(20), PackageTime = TimeSpan.FromMinutes(5), Fresh = TimeSpan.FromMinutes(10);

    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly string _host = "https://ahmetelcin.github.io/Masthead/plugins", _key = UpdateKey.PublicKey;
    private readonly string? _file;
    private readonly PluginFolder _folder;
    private readonly Version _app;
    /// <summary>Biri kurulurken istenenler; basılış sırasıyla kurulur.</summary>
    private readonly List<StoreEntry> _queue = [];
    private long _loaded;

    /// <param name="file">Mağazanın hatırladıkları; <c>null</c> ise saklanmaz.</param>
    /// <param name="testHost">Yalnızca Debug derlemesinde: GitHub yerine kullanılan adres.</param>
    /// <param name="testKey">Yalnızca Debug derlemesinde: açık anahtar.</param>
    public PluginStore(string? file, PluginFolder folder, Version app, string? testHost = null, string? testKey = null)
    {
        (_file, _folder, _app) = (file, folder, app);
#if DEBUG
        if (testHost is not null && testKey is not null)
            (_host, _key) = (testHost, testKey);
#endif
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Masthead/{app}");
        State = StoreState.Parse(Read(file));
    }

    public StoreState State { get; private set; }

    /// <summary>Henüz alınmadıysa <c>null</c>.</summary>
    public StoreCatalog? Catalog { get; private set; }

    public bool Loading { get; private set; }

    /// <summary>Şu an kurulan eklenti.</summary>
    public string? Installing { get; private set; }

    public bool IsQueued(string id) => _queue.Any(e => e.Id == id);

    /// <summary>Kullanıcıya söylenecek son sorun; yoksa boş.</summary>
    public string Status { get; private set; } = "";

    /// <summary>Kurulan hâl onaylandı: (kimlik, özet).</summary>
    public Action<string, string> Approve { get; init; } = (_, _) => { };

    /// <summary>Dosyaları yerinde; çalışan adaya eklenir.</summary>
    public Action<string> Added { get; init; } = _ => { };

    /// <summary>Kaldırılmadan önce kapatılır.</summary>
    public Action<string> Removing { get; init; } = _ => { };

    /// <summary>İlk kez kuruldu.</summary>
    public Action<string> Counted { get; init; } = _ => { };

    public event Action? Changed;

    /// <summary>Ada açılırken, eklentiler okunmadan önce: bekleyen güncelleme ve kaldırmaları uygular.</summary>
    /// <returns>Onaylanacak özetler.</returns>
    public IReadOnlyDictionary<string, string> Start()
    {
        var waiting = State.Waiting;
        var updated = _folder.Apply(waiting, text => FileLog.Write("store", text));
        foreach (string id in waiting.Keys.Where(id => !_folder.IsWaiting(id)))
            Save(State.Wait(id, null));
        return updated.ToDictionary(id => id, id => waiting[id]);
    }

    public bool Fits(StoreEntry entry) => entry.Fits(_app);

    /// <summary>Güncelleme veya kaldırma ada yeniden açılınca bitecek.</summary>
    public bool IsWaiting(string id) => _folder.IsWaiting(id);

    /// <param name="force">Az önce alınmış olsa da yeniden alınır.</param>
    public async Task LoadAsync(bool force = false)
    {
        if (Loading || !force && Catalog is not null && System.Diagnostics.Stopwatch.GetElapsedTime(_loaded) < Fresh)
            return;
        Loading = true;
        Report("");
        string problem = "";
        try
        {
            using var stop = new CancellationTokenSource(ListTime);
            byte[] file = await GetAsync(StoreCatalog.SignedName, StoreCatalog.MaxSigned, stop.Token);
            var catalog = UpdateSignature.OpenPlugins(file, _key) is { } signed ? StoreCatalog.Parse(Encoding.UTF8.GetString(signed)) : null;
            if (catalog is null || catalog.Serial < State.Serial)
            {
                FileLog.Write("store", catalog is null ? "The plugin list was refused: bad signature" : $"The plugin list was refused: {catalog.Serial} is older than {State.Serial}");
                problem = Texts.Get("store.badList");
            }
            else
            {
                Catalog = catalog;
                _loaded = System.Diagnostics.Stopwatch.GetTimestamp();
                if (catalog.Serial > State.Serial)
                    Save(State with { Serial = catalog.Serial });
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            problem = Texts.Get("store.offline");
        }
        Loading = false;
        Report(problem);
    }

    /// <summary>Kurar veya günceller; başka biri kuruluyorsa sıraya alır. Yeni eklenti kapalı gelir.</summary>
    public async Task InstallAsync(StoreEntry entry)
    {
        if (!Fits(entry) || Installing == entry.Id || IsQueued(entry.Id))
            return;
        _queue.Add(entry);
        if (Installing is not null)
        {
            Changed?.Invoke();
            return;
        }
        string problem = "";
        while (_queue.Count > 0)
        {
            var next = _queue[0];
            _queue.RemoveAt(0);
            Installing = next.Id;
            Report(problem);
            // Sıradaki kurulunca öncekinin sorunu kaybolmasın.
            if (await InstallOneAsync(next) is { Length: > 0 } failed)
                problem = failed;
        }
        Installing = null;
        Report(problem);
    }

    /// <returns>Kullanıcıya söylenecek sorun; yoksa boş.</returns>
    private async Task<string> InstallOneAsync(StoreEntry entry)
    {
        try
        {
            using var stop = new CancellationTokenSource(PackageTime);
            byte[] package = await GetAsync(entry.File, entry.Size, stop.Token);
            var (hash, ready) = await Task.Run(() =>
            {
                using var stream = new MemoryStream(package);
                var done = _folder.Install(stream, entry);
                // Kapalı duran eklentinin dosyaları kilitli değildir, hemen yenilenir.
                return done.Ready ? done : (done.Hash, _folder.Apply(new Dictionary<string, string> { [entry.Id] = done.Hash }, _ => { }).Contains(entry.Id));
            }, CancellationToken.None);
            Save(State.Wait(entry.Id, ready ? null : hash).Own(entry.Id, installed: true));
            if (ready)
            {
                Approve(entry.Id, hash);
                Added(entry.Id);
            }
            if (!State.Counted.Contains(entry.Id))
            {
                Save(State.Count(entry.Id));
                Counted(entry.Id);
            }
            FileLog.Write("store", $"{entry.Id} {entry.Version} installed{(ready ? "" : ", waiting for a restart")}");
            return "";
        }
        catch (PluginException e)
        {
            FileLog.Write("store", $"{entry.Id} was refused: {e.InnerException?.Message}");
            return e.Message;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            FileLog.Write("store", $"Couldn't install {entry.Id}: {(e as HttpRequestException)?.StatusCode?.ToString() ?? e.GetType().Name}");
            return Texts.Get("store.failed");
        }
    }

    public void Remove(string id)
    {
        string problem = "";
        try
        {
            Removing(id);
            Save(State.Wait(id, null).Own(id, installed: false));
            _folder.Remove(id);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem = Texts.Get("store.removeFailed");
            FileLog.Write("store", $"Couldn't remove {id}: {e.GetType().Name}");
        }
        Report(problem);
    }

    private async Task<byte[]> GetAsync(string name, long max, CancellationToken ct)
    {
        using var response = await _http.GetAsync($"{_host}/{name}", HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var from = await response.Content.ReadAsStreamAsync(ct);
        using var to = new MemoryStream();
        var buffer = new byte[64 * 1024];
        for (int read; (read = await from.ReadAsync(buffer, ct)) > 0;)
        {
            if (to.Length + read > max)
                throw new IOException("Too big");
            to.Write(buffer, 0, read);
        }
        return to.ToArray();
    }

    private void Report(string status)
    {
        Status = status;
        Changed?.Invoke();
    }

    private void Save(StoreState state)
    {
        State = state;
        if (_file is null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file + ".tmp", state.Serialize());
            File.Move(_file + ".tmp", _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("store", $"Couldn't save the store's state: {e.GetType().Name}");
        }
    }

    private static string? Read(string? file)
    {
        try
        {
            return file is not null && File.Exists(file) ? File.ReadAllText(file) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
