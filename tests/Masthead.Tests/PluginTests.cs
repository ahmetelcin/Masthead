using System.Collections.Concurrent;
using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Core.Plugins;
using Masthead.Core.State;

namespace Masthead.Tests;

public sealed class PluginTests : IDisposable
{
    private static readonly string Built = Path.Combine(AppContext.BaseDirectory, "plugins");
    private readonly string _root = Directory.CreateTempSubdirectory("ada-eklenti").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Json(string id = "ornek", int api = 1, string file = "a.dll") =>
        $$"""{"id":"{{id}}","name":"Ad","version":"2","api":{{api}},"file":"{{file}}","pages":[{"id":"p"},{"id":"p"},{"name":"kimliksiz"},null]}""";

    private void Add(string folder, string json, string? dll = "a.dll")
    {
        string path = Directory.CreateDirectory(Path.Combine(_root, folder)).FullName;
        File.WriteAllText(Path.Combine(path, "plugin.json"), json);
        if (dll is not null)
            File.WriteAllText(Path.Combine(path, dll), "DLL değil");
    }

    [Fact]
    public void Manifest_reads_pages_and_skips_broken_ones()
    {
        var manifest = PluginManifest.Parse(Json(), "ornek");
        Assert.Equal(("Ad", "2", "a.dll"), (manifest.Name, manifest.Version, manifest.File));
        Assert.Equal([new PluginPage(new("ornek", "p"), "Ad", null)], manifest.Pages);
    }

    [Theory]
    [InlineData("ornek", 2, "a.dll")]
    [InlineData("baska", 1, "a.dll")]
    [InlineData("Ornek", 1, "a.dll")]
    [InlineData("../ornek", 1, "a.dll")]
    [InlineData("ornek", 1, "../a.dll")]
    [InlineData("ornek", 1, "C:/a.dll")]
    [InlineData("ornek", 1, "a.exe")]
    [InlineData("ornek", 1, "")]
    public void Unsafe_or_unsupported_manifest_is_refused(string id, int api, string file) =>
        Assert.Throws<PluginException>(() => PluginManifest.Parse(Json(id, api, file), "ornek"));

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void Broken_manifest_is_refused(string json) => Assert.Throws<PluginException>(() => PluginManifest.Parse(json, "ornek"));

    [Fact]
    public void Scan_reports_every_folder_without_running_it()
    {
        Assert.Empty(PluginLoader.Scan(Path.Combine(_root, "yok"), []));
        Add("bozuk", "{");
        Add("dllsiz", Json("dllsiz"), dll: null);
        Add("iyi", Json("iyi"));
        Add("sonar", Json("sonar"));
        Directory.CreateDirectory(Path.Combine(_root, "zbos"));
        var found = PluginLoader.Scan(_root, ["sonar"]);
        Assert.Equal(["bozuk", "dllsiz", "iyi", "sonar", "zbos"], found.Select(p => p.Folder));
        Assert.Equal(["iyi"], found.Where(p => p.Error is null).Select(p => p.Folder));
    }

    [Fact]
    public async Task Plugin_runs_inside_the_island_and_its_errors_close_only_it()
    {
        var info = Assert.Single(PluginLoader.Scan(Built, []));
        Assert.Null(info.Error);
        var page = Assert.Single(info.Manifest!.Pages).Key;
        var state = new IslandStateMachine(new ContentOrder([]));
        var ui = new BlockingCollection<Action>();
        var log = new ConcurrentQueue<string>();
        await using var host = new ModuleHost(state, ui.Add, (id, message, e) => log.Enqueue($"{id}: {message} {e?.Message}"));

        var switches = new ModuleSwitches(host, [new("ornek", "Örnek", () => PluginLoader.Create(Built, info.Manifest), IsPlugin: true),
            new("iyi", "İyi", () => PluginLoader.Create(_root, PluginLoader.Scan(_root, [])[0].Manifest!), IsPlugin: true)], []);
        int faults = 0;
        switches.Faulted += () => faults++;
        switches.Set("ornek", true);
        host.SetPanelOpen(true);
        PumpUntil(() => Text() == "0 kez basıldı");
        host.InvokeAction(page, "artir");
        PumpUntil(() => Text() == "1 kez basıldı");
        host.InvokeAction(page, "hata");
        PumpUntil(() => Text() is null);
        PumpUntil(() => faults == 1);
        Assert.Equal((false, "Hata verip kapandı"), (switches.IsOn("ornek"), switches.FaultOf("ornek")));
        switches.Set("ornek", true);
        Assert.Null(switches.FaultOf("ornek"));

        // DLL'i bozuk olan da aynı yoldan kapanır.
        Add("iyi", Json("iyi"));
        switches.Set("iyi", true);
        PumpUntil(() => faults == 2);
        Assert.Equal("DLL yüklenemedi", switches.FaultOf("iyi"));
        Assert.Contains(log, l => l.StartsWith("iyi:", StringComparison.Ordinal) && l.Contains("yüklenemedi", StringComparison.Ordinal));

        string? Text() => state.Available.FirstOrDefault(e => e.Key == page)?.Content.Text;

        void PumpUntil(Func<bool> done)
        {
            var limit = DateTime.UtcNow.AddSeconds(5);
            while (!done())
            {
                Assert.True(DateTime.UtcNow < limit, string.Join('\n', log));
                if (ui.TryTake(out var action, 20))
                    action();
            }
        }
    }

    [Fact]
    public async Task Changed_plugin_stays_off_until_it_is_approved_again()
    {
        // DLL sahte: yüklenemezse onaydan geçmiş, "değişti" derse geçmemiştir. Gerçeği yüklenince klasör silinemezdi.
        Add("ornek", Json());
        string folder = Path.Combine(_root, "ornek");
        var manifest = PluginLoader.Scan(_root, [])[0].Manifest!;

        // Özet tutulmadan önce açık olan, o hâliyle kabul edilir.
        var trust = new PluginTrust(null, ["ornek"]);
        Assert.True(await Runs(trust));
        string first = trust.Approved["ornek"];
        Assert.True(await Runs(trust = new PluginTrust(trust.Approved, ["ornek"])));

        // DLL dışındaki bir dosya da sayılır.
        File.WriteAllText(Path.Combine(folder, "ek.dll"), "yeni");
        string? refused = null;
        trust.Refused += id => refused = id;
        Assert.False(await Runs(trust));
        Assert.Equal(("ornek", first), (refused, trust.Approved["ornek"]));
        trust.Approve("ornek");
        Assert.True(await Runs(trust));
        Assert.NotEqual(first, trust.Approved["ornek"]);

        // Kapalıyken değişmişse ilk açış yalnızca haber verir.
        File.Delete(Path.Combine(folder, "ek.dll"));
        trust.Approve("ornek");
        Assert.False(await Runs(trust));
        trust.Approve("ornek");
        Assert.True(await Runs(trust));

        async Task<bool> Runs(PluginTrust with)
        {
            await using var module = PluginLoader.Create(_root, manifest, with);
            var error = await Assert.ThrowsAsync<PluginException>(() => module.OnPanelAsync(false, CancellationToken.None));
            return error.Message == "DLL yüklenemedi";
        }
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)] // Hiç açılmayanın kodu çalışmaz.
    [InlineData(false, true, false)]
    public async Task Removed_plugin_cleans_up_only_if_it_asked_to_and_was_approved(bool asks, bool approved, bool cleaned)
    {
        // Yüklenen DLL silinemez; klasör testlerin yanında kalır ve her seferinde yeniden yazılır.
        string root = Path.Combine(AppContext.BaseDirectory, $"plugins-{asks}-{approved}");
        string folder = Directory.CreateDirectory(Path.Combine(root, "ornek")).FullName;
        File.Delete(Path.Combine(root, "temizlendi"));
        foreach (string file in Directory.GetFiles(Path.Combine(Built, "ornek")))
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), overwrite: true);
        string json = File.ReadAllText(Path.Combine(folder, PluginManifest.FileName));
        File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), asks ? json.Replace("\"api\": 1,", "\"api\": 1, \"cleansUp\": true,", StringComparison.Ordinal) : json);
        var manifest = PluginLoader.Read(folder, []).Manifest!;
        Assert.Equal(asks, manifest.CleansUp);
        var trust = new PluginTrust(null, approved ? ["ornek"] : []);
        if (approved)
        {
            await using var module = PluginLoader.Create(root, manifest, trust);
            await module.OnPanelAsync(false, default);
        }
        var log = new List<string>();
        await PluginLoader.CleanUpAsync(root, manifest, trust, log.Add);
        Assert.Empty(log);
        Assert.Equal(cleaned, File.Exists(Path.Combine(root, "temizlendi")));
    }

    [Fact]
    public void Approved_files_are_saved()
    {
        Assert.Null(IslandSettings.Parse("{}")!.PluginHashes);
        var saved = IslandSettings.Parse((IslandSettings.Empty with { PluginHashes = new Dictionary<string, string> { ["a"] = "12" } }).Serialize())!;
        Assert.Equal("12", saved.PluginHashes!["a"]);
    }
}
