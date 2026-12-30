using System.Reflection;
using System.Runtime.Loader;
using Masthead.Core.Languages;
using Masthead.Core.Modules;

namespace Masthead.Core.Plugins;

/// <param name="Folder">Klasörün adı.</param>
/// <param name="Manifest">Okunamadıysa <c>null</c>.</param>
/// <param name="Error">Neden kullanılamadığı.</param>
public sealed record PluginInfo(string Folder, PluginManifest? Manifest, string? Error = null);

/// <param name="Folder">Eklenti klasörlerinin durduğu yer.</param>
/// <param name="Found">Ada açılırken bulunanlar; sonradan eklenenler yeniden açılınca görülür.</param>
public sealed record PluginList(string Folder, IReadOnlyList<PluginInfo> Found)
{
    public IReadOnlyList<PluginInfo> Found { get; private set; } = Found;

    /// <summary>Mağazadan kurulan, ada açıkken eklenir; güncellenen eskisinin yerine geçer.</summary>
    public void Set(PluginInfo plugin) => Found = [.. Found.Where(p => p.Folder != plugin.Folder), plugin];

    public void Remove(string folder) => Found = [.. Found.Where(p => p.Folder != folder)];

    public IEnumerable<PluginManifest> Usable => Found.Where(p => p.Error is null).Select(p => p.Manifest!);
}

/// <summary>
/// Eklentiler adanın içinde çalışır: her biri kendi klasöründe bir <c>plugin.json</c> ve DLL'dir. Adanın
/// yapabildiği her şeyi yapabilirler, bu yüzden DLL ancak kullanıcı eklentiyi açınca yüklenir.
/// </summary>
public static class PluginLoader
{
    private const int MaxManifest = 64 * 1024;
    private static readonly TimeSpan CleanUpTime = TimeSpan.FromSeconds(5);

    /// <summary>Yalnızca tanıtım dosyalarını okur; eklentinin kodu çalışmaz.</summary>
    /// <param name="taken">Yerleşik modüllerin kimlikleri; eklenti bunların yerine geçemez.</param>
    public static IReadOnlyList<PluginInfo> Scan(string root, IReadOnlyCollection<string> taken)
    {
        try
        {
            return !Directory.Exists(root) ? []
                : [.. Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal).Select(folder => Read(folder, taken))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [new PluginInfo(root, null, e.Message)];
        }
    }

    public static PluginInfo Read(string folder, IReadOnlyCollection<string> taken)
    {
        string name = Path.GetFileName(folder);
        try
        {
            var file = new FileInfo(Path.Combine(folder, PluginManifest.FileName));
            if (!file.Exists)
                return new PluginInfo(name, null, Missing(PluginManifest.FileName));
            if (file.Length > MaxManifest)
                return new PluginInfo(name, null, Texts.Get("plugin.tooBig"));
            var manifest = PluginManifest.Parse(File.ReadAllText(file.FullName), name);
            return new PluginInfo(name, manifest, taken.Contains(manifest.Id) ? Texts.Get("plugin.idTaken")
                : File.Exists(Path.Combine(folder, manifest.File)) ? null : Missing(manifest.File));
        }
        catch (Exception e) when (e is PluginException or IOException or UnauthorizedAccessException)
        {
            return new PluginInfo(name, null, e.Message);
        }
    }

    private static string Missing(string file) => Texts.Format("plugin.missing", ("file", file));

    /// <summary>DLL, modül başlatılınca yüklenir; yüklenemezse yalnızca o modül kapanır.</summary>
    /// <param name="trust">Verilirse yalnızca onaylanan hâli çalışır.</param>
    public static IIslandModule Create(string root, PluginManifest manifest, PluginTrust? trust = null) =>
        new PluginModule(manifest.Id, () => Load(Path.Combine(Path.GetFullPath(root), manifest.Id, manifest.File), manifest.Id, trust));

    /// <summary>Kaldırılan eklentiye, başka programlara yazdıklarını sildirir. Kullanıcının hiç açmadığı eklentinin kodu çalışmaz.</summary>
    public static async Task CleanUpAsync(string root, PluginManifest manifest, PluginTrust trust, Action<string> log)
    {
        if (!manifest.CleansUp || !trust.Approved.ContainsKey(manifest.Id))
            return;
        try
        {
            using var limit = new CancellationTokenSource(CleanUpTime);
            await using var module = Create(root, manifest, trust);
            await module.CleanUpAsync(limit.Token).WaitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (Exception e) // Eklentinin hatası kaldırmayı durdurmasın.
        {
            log($"{manifest.Id} couldn't clean up: {e.GetType().Name}: {e.Message}");
        }
    }

    private static (IIslandModule Module, PluginFiles? Files) Load(string path, string id, PluginTrust? trust)
    {
        PluginFiles? files = null;
        bool loaded = false;
        try
        {
            files = trust is null ? null : new PluginFiles(Path.GetDirectoryName(path)!);
            if (files is not null && !trust!.Check(id, files.Hash))
                throw new PluginException(Texts.Get("plugin.changed"));
            var types = new Context(path).LoadFromAssemblyPath(path).GetExportedTypes()
                .Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(IIslandModule))).ToArray();
            if (types.Length != 1)
                throw new PluginException(Texts.Format("plugin.oneModule", ("count", types.Length)));
            var module = (IIslandModule)Activator.CreateInstance(types[0])!;
            if (module.Id != id)
                throw new PluginException(Texts.Format("plugin.idDiffers", ("module", module.Id), ("id", id)));
            loaded = true;
            return (module, files);
        }
        catch (Exception e) when (e is not PluginException)
        {
            throw new PluginException(Texts.Get("plugin.dllFailed"), e is TargetInvocationException { InnerException: { } inner } ? inner : e);
        }
        finally
        {
            if (!loaded)
                files?.Dispose();
        }
    }

    /// <summary>
    /// Eklentinin kendi kütüphaneleri başka eklentilerinkiyle karışmaz. Adanın zaten yüklediği
    /// kütüphaneler ortaktır, yoksa <see cref="IIslandModule"/> iki ayrı tür olurdu.
    /// </summary>
    private sealed class Context(string path) : AssemblyLoadContext(Path.GetFileNameWithoutExtension(path))
    {
        private readonly AssemblyDependencyResolver _resolver = new(path);

        protected override Assembly? Load(AssemblyName name) =>
            name.Name == typeof(IIslandModule).Assembly.GetName().Name ? typeof(IIslandModule).Assembly
                : _resolver.ResolveAssemblyToPath(name) is { } found ? LoadFromAssemblyPath(found) : null;

        protected override nint LoadUnmanagedDll(string name) =>
            _resolver.ResolveUnmanagedDllToPath(name) is { } found ? LoadUnmanagedDllFromPath(found) : 0;
    }

    /// <summary>Yükleme hatası da modülün kendi hatası gibi ele alınsın diye DLL'i ilk çağrıda yükler.</summary>
    private sealed class PluginModule(string id, Func<(IIslandModule Module, PluginFiles? Files)> load) : IIslandModule
    {
        private readonly Lazy<(IIslandModule Module, PluginFiles? Files)> _inner = new(load);

        public string Id => id;

        public Task StartAsync(IIslandContext context, CancellationToken ct) => _inner.Value.Module.StartAsync(context, ct);

        public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => _inner.Value.Module.OnActionAsync(contentId, actionId, ct);

        public Task OnReplyAsync(string contentId, string replyId, string text, CancellationToken ct) =>
            _inner.Value.Module.OnReplyAsync(contentId, replyId, text, ct);

        public Task OnSliderAsync(string contentId, string sliderId, double value, CancellationToken ct) =>
            _inner.Value.Module.OnSliderAsync(contentId, sliderId, value, ct);

        public Task OnPanelAsync(bool open, CancellationToken ct) => _inner.Value.Module.OnPanelAsync(open, ct);

        public Task OnSlotsAsync(IReadOnlyCollection<Content.ClosedSlot> slots, CancellationToken ct) => _inner.Value.Module.OnSlotsAsync(slots, ct);

        public Task OnSeekAsync(string contentId, TimeSpan position, CancellationToken ct) => _inner.Value.Module.OnSeekAsync(contentId, position, ct);

        public Task OnSettingsAsync(CancellationToken ct) => _inner.Value.Module.OnSettingsAsync(ct);

        public Task CleanUpAsync(CancellationToken ct) => _inner.Value.Module.CleanUpAsync(ct);

        public async ValueTask DisposeAsync()
        {
            if (!_inner.IsValueCreated)
                return;
            try
            {
                await _inner.Value.Module.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                _inner.Value.Files?.Dispose();
            }
        }
    }
}
