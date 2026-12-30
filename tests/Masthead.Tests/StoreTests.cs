using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Masthead.App.Updates;
using Masthead.Core.Plugins;
using Masthead.Core.Store;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace Masthead.Tests;

public sealed class StoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ada-magaza").FullName;
    private readonly PluginFolder _folder;

    public StoreTests() => _folder = new(Path.Combine(_root, "plugins"), Path.Combine(_root, "waiting"));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Manifest(string id = "ornek", string version = "1.0") =>
        $$"""{"id":"{{id}}","name":"Example","version":"{{version}}","api":1,"file":"a.dll","author":"Ada","description":"Does it.","pages":[{"id":"p","glyph":"G"}]}""";

    private static MemoryStream Zip(params (string Name, string Text)[] files)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in files)
            {
                using var to = zip.CreateEntry(name).Open();
                to.Write(Encoding.UTF8.GetBytes(text));
            }
        }
        stream.Position = 0;
        return stream;
    }

    private static MemoryStream Good(string version = "1.0", string dll = "dll") => Zip(("plugin.json", Manifest(version: version)), ("a.dll", dll));

    private static StoreEntry Entry(MemoryStream package, string id = "ornek", string version = "1.0") =>
        new(id, "", "", "", StoreCatalog.ReadVersion(version)!, "", Convert.ToHexString(SHA256.HashData(package.ToArray())), package.Length);

    private string Place(string file = "") => Path.Combine(_root, "plugins", "ornek", file);

    private IReadOnlyList<string> Apply(string hash) => _folder.Apply(new Dictionary<string, string> { ["ornek"] = hash }, _ => { });

    [Fact]
    public void New_plugin_is_usable_at_once_and_its_hash_is_trusted()
    {
        using var package = Good();
        var (hash, ready) = _folder.Install(package, Entry(package));
        Assert.True(ready);
        Assert.Null(Assert.Single(PluginLoader.Scan(Path.Combine(_root, "plugins"), [])).Error);
        var trust = new PluginTrust(new Dictionary<string, string>(), []);
        trust.Approve("ornek", hash);
        // Kurulurken onaylanan özet, yüklerken bakılanla aynıdır.
        var switched = PluginLoader.Create(Path.Combine(_root, "plugins"), PluginManifest.Parse(Manifest(), "ornek"), trust);
        var e = Assert.Throws<PluginException>(() => { _ = switched.StartAsync(null!, default); });
        Assert.NotNull(e.InnerException); // DLL sahte olduğu için yüklenemedi; özeti geçti.
        trust.Forget("ornek");
        Assert.Empty(trust.Approved);
    }

    [Theory]
    [InlineData("../a.txt")]
    [InlineData("x/../../a.txt")]
    [InlineData("/a.txt")]
    [InlineData("C:/a.txt")]
    [InlineData("x\\a.txt")]
    [InlineData("a.txt:gizli")]
    [InlineData("nul.txt")]
    [InlineData("COM1")]
    [InlineData("x/")]
    [InlineData("a.dll")]
    [InlineData("A.DLL")]
    public void Package_with_an_unsafe_name_leaves_nothing_behind(string name)
    {
        using var package = Zip(("plugin.json", Manifest()), ("a.dll", "x"), (name, "x"));
        var e = Record.Exception(() => _folder.Install(package, Entry(package)));
        Assert.True(e is PluginException or IOException, e?.ToString());
        Assert.False(Directory.Exists(Place()));
        Assert.False(_folder.IsWaiting("ornek"));
        Assert.Empty(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Package_that_isnt_the_listed_one_is_refused()
    {
        using var package = Good();
        var entry = Entry(package);
        using var other = Good(dll: "başka");
        void Refused(MemoryStream p, StoreEntry e) => Assert.Throws<PluginException>(() => _folder.Install(p, e));
        Refused(other, entry);
        Refused(package, entry with { Size = entry.Size + 1 });
        Refused(package, entry with { Id = "baska" });
        Refused(package, entry with { Version = new(2, 0, 0) });
        using var missing = Zip(("plugin.json", Manifest()));
        Refused(missing, Entry(missing));
        using var broken = new MemoryStream([1, 2, 3]);
        Refused(broken, Entry(broken));
        using var bomb = Zip(("plugin.json", Manifest()), ("a.dll", new string('0', 101 * 1024 * 1024)));
        Refused(bomb, Entry(bomb));
        Assert.False(Directory.Exists(Place()));
    }

    [Fact]
    public void Update_waits_for_a_restart_and_brings_its_hash()
    {
        using var first = Good();
        _folder.Install(first, Entry(first));
        using var second = Good("1.1", "yeni");
        var (hash, ready) = _folder.Install(second, Entry(second, version: "1.1"));
        Assert.Equal((false, true, "dll"), (ready, _folder.IsWaiting("ornek"), File.ReadAllText(Place("a.dll"))));
        // Çalışan eklentinin dosyası kilitliyse eskisi bütün kalır, sonra yeniden denenir.
        using (File.Open(Place("a.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Empty(Apply(hash));
        Assert.Equal("dll", File.ReadAllText(Place("a.dll")));
        Assert.True(File.Exists(Place("plugin.json")));
        Assert.Equal(["ornek"], Apply(hash));
        Assert.Equal(("yeni", false), (File.ReadAllText(Place("a.dll")), _folder.IsWaiting("ornek")));
        Assert.Empty(Apply(hash));
        // Beklerken değiştirilen dosya kurulmaz.
        _folder.Install(first, Entry(first));
        File.AppendAllText(Path.Combine(_root, "waiting", "new", "ornek", "a.dll"), "!");
        Assert.Empty(Apply(hash));
        Assert.Equal(("yeni", false), (File.ReadAllText(Place("a.dll")), _folder.IsWaiting("ornek")));
    }

    [Fact]
    public void Updating_one_running_plugin_leaves_the_others_waiting()
    {
        string[] ids = ["bir", "iki", "uc"];
        var hashes = new Dictionary<string, string>();
        string File(string id) => Path.Combine(_root, "plugins", id, "a.dll");
        void Install(string id, string version)
        {
            using var package = Zip(("plugin.json", Manifest(id, version)), ("a.dll", version));
            hashes[id] = _folder.Install(package, Entry(package, id, version)).Hash;
        }
        foreach (string id in ids)
            Install(id, "1.0");
        var running = ids.Select(id => System.IO.File.Open(File(id), FileMode.Open, FileAccess.Read, FileShare.Read)).ToList();
        foreach (string id in ids)
        {
            Install(id, "1.1");
            Assert.False(_folder.Update(id, hashes[id], _ => { }));
        }
        Assert.All(ids, id => Assert.True(_folder.IsWaiting(id), id));
        // Biri kapalıysa hemen güncellenir, öbürleri yine bekler.
        running[1].Dispose();
        Assert.True(_folder.Update("iki", hashes["iki"], _ => { }));
        Assert.Equal([true, false, true], ids.Select(_folder.IsWaiting));
        running.ForEach(f => f.Dispose());
        Assert.Equal(["bir", "uc"], _folder.Apply(hashes, _ => { }).Order());
        Assert.All(ids, id => Assert.Equal("1.1", System.IO.File.ReadAllText(File(id))));
    }

    [Fact]
    public void Removing_a_running_plugin_waits_for_a_restart()
    {
        using var package = Good();
        _folder.Install(package, Entry(package));
        using (File.Open(Place("a.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.False(_folder.Remove("ornek"));
        Assert.True(File.Exists(Place("plugin.json")));
        Apply("");
        Assert.False(Directory.Exists(Place()));
        Assert.True(_folder.Remove("ornek"));
        Assert.Throws<ArgumentException>(() => _folder.Remove(".."));
        // Kaldırılmayı beklerken yeniden kurulursa kalır.
        _folder.Install(package, Entry(package));
        using (File.Open(Place("a.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
            _folder.Remove("ornek");
        Apply(_folder.Install(package, Entry(package)).Hash);
        Assert.True(Directory.Exists(Place()));
    }

    [Fact]
    public void Catalog_skips_what_it_doesnt_understand()
    {
        string hash = new('a', 64);
        string Row(string id, string version = "1.0", string? file = null, int size = 5) =>
            $$"""{"id":"{{id}}","name":"X","names":{"tr":"Türkçe"},"version":"{{version}}","api":1,"file":"{{file ?? $"{id}-{version}.zip"}}","sha256":"{{hash}}","size":{{size}},"yeni":true}""";
        var catalog = StoreCatalog.Parse($$"""{"serial":3,"plugins":[{{Row("a")}},{{Row("a")}},{{Row("../b")}},{{Row("c", "1.0-beta")}},{{Row("d", file: "http://x/d.zip")}},{{Row("e", size: 0)}},{{Row("nul")}},null]}""")!;
        Assert.Equal((3, "a", "Türkçe"), (catalog.Serial, Assert.Single(catalog.Plugins).Id, catalog.Plugins[0].Name));
        Assert.True(catalog.Plugins[0].Fits(new(1, 0, 0)));
        Assert.False((catalog.Plugins[0] with { MinApp = new(1, 1, 0) }).Fits(new(1, 0, 0)));
        Assert.False((catalog.Plugins[0] with { Api = 2 }).Fits(new(1, 0, 0)));
        Assert.Null(StoreCatalog.Parse("bozuk"));
        Assert.Null(StoreCatalog.Parse("""{"plugins":[]}"""));
    }

    [Fact]
    public void Catalog_signature_covers_every_byte_and_only_catalogs()
    {
        var key = new Ed25519PrivateKeyParameters(new SecureRandom());
        string Sign(byte[] message)
        {
            var signer = new Ed25519Signer();
            signer.Init(true, key);
            signer.BlockUpdate(message, 0, message.Length);
            return Convert.ToBase64String(signer.GenerateSignature());
        }
        string open = Convert.ToBase64String(key.GeneratePublicKey().GetEncoded());
        byte[] catalog = Encoding.UTF8.GetBytes("""{"serial":1}""");
        string good = Sign(UpdateSignature.MessageForPlugins(catalog));
        Assert.True(UpdateSignature.VerifyPlugins(catalog, good + "\n", open));
        Assert.False(UpdateSignature.VerifyPlugins([.. catalog, 32], good, open));
        Assert.False(UpdateSignature.VerifyPlugins(catalog, "bozuk", open));
        byte[] file = UpdateSignature.JoinPlugins(catalog, good + "\n");
        Assert.Equal(catalog, UpdateSignature.OpenPlugins(file, open));
        Assert.Null(UpdateSignature.OpenPlugins([.. file, 32], open));
        Assert.Null(UpdateSignature.OpenPlugins(catalog, open));
        Assert.Null(UpdateSignature.OpenPlugins([], open));
        // Aynı anahtarın güncelleme imzası liste yerine geçmez.
        Assert.False(UpdateSignature.VerifyPlugins(catalog, Sign(UpdateSignature.MessageFor(Convert.ToHexStringLower(SHA256.HashData(catalog)))), open));
    }

    [Fact]
    public void Packed_plugins_install_and_a_change_needs_a_new_version()
    {
        string built = Path.Combine(_root, "built"), output = Path.Combine(_root, "out"), one = Path.Combine(built, "ornek");
        Directory.CreateDirectory(one);
        File.WriteAllText(Path.Combine(one, "plugin.json"), Manifest());
        File.WriteAllText(Path.Combine(one, "a.dll"), "dll");
        File.WriteAllText(Path.Combine(one, "a.pdb"), "pdb");
        void Pack(int serial)
        {
            byte[] json = PluginPacker.Pack(built, output)!;
            File.WriteAllBytes(Path.Combine(output, "catalog.json"), json);
            Assert.Equal(serial, StoreCatalog.Parse(Encoding.UTF8.GetString(json))!.Serial);
        }
        Pack(1);
        Assert.Null(PluginPacker.Pack(built, output));
        var entry = StoreCatalog.Parse(File.ReadAllText(Path.Combine(output, "catalog.json")))!.Plugins[0];
        Assert.Equal(("Example", "Does it.", "Ada", "G"), (entry.Name, entry.Description, entry.Author, entry.Glyph));
        using (var package = File.OpenRead(Path.Combine(output, entry.File)))
            _folder.Install(package, entry);
        Assert.False(File.Exists(Place("a.pdb")));

        File.WriteAllText(Path.Combine(one, "a.dll"), "yeni");
        Assert.Throws<InvalidDataException>(() => PluginPacker.Pack(built, output));
        File.WriteAllText(Path.Combine(one, "plugin.json"), Manifest(version: "1.1"));
        Pack(2);
        Assert.Equal(["ornek-1.1.zip"], Directory.GetFiles(output, "*.zip").Select(Path.GetFileName));
    }

    [Fact]
    public void Store_remembers_the_newest_list_and_what_waits()
    {
        var state = StoreState.Empty with { Serial = 4 };
        state = state.Own("a", true).Own("b", true).Own("b", true).Own("a", false).Wait("a", "x").Wait("b", "y").Wait("a", null).Count("b").Count("b");
        var read = StoreState.Parse(state.Serialize());
        Assert.Equal((4, "y"), (read.Serial, Assert.Single(read.Waiting).Value));
        Assert.Equal(["b"], read.Counted);
        Assert.Equal(["b"], read.Installed);
        Assert.Equal(StoreState.Empty, StoreState.Parse("bozuk"));
        Assert.Equal(0, StoreState.Parse("""{"serial":-3,"waiting":{"../a":"x"},"counted":["../a",null]}""") is var odd ? odd.Serial + odd.Waiting.Count + odd.Counted.Count : -1);
    }

    [Fact]
    public void Server_answers_are_cleaned()
    {
        var stats = StoreReviews.ReadStats("""[{"id":"a","downloads":3,"rating":4.5,"ratings":2},{"id":"b","downloads":-1,"rating":null,"ratings":0},null]""");
        Assert.Equal((3, 4.5, null, 0), (stats["a"].Downloads, stats["a"].Rating, stats["b"].Rating, stats["b"].Downloads));
        string id = Guid.NewGuid().ToString();
        var review = Assert.Single(StoreReviews.ReadReviews($$"""[{"id":"{{id}}","name":"A\nB\u202e","stars":9,"body":"x\u0007\ny{{new string('z', 2000)}}","at":"2026-12-26T10:00:00+00:00","mine":true},{"id":"kötü"}]"""));
        Assert.Equal(("A B", 5, true, false, 1000), (review.Name, review.Stars, review.Mine, review.Owner, review.Text.Length));
        Assert.StartsWith("x\ny", review.Text, StringComparison.Ordinal);
        Assert.Equal(new StoreProfile(null, "ada", false), StoreReviews.ReadProfile("""[{"name":null,"suggested":"ada","owner":false}]"""));
        Assert.Throws<System.Text.Json.JsonException>(() => StoreReviews.ReadProfile("[]"));
        Assert.Equal("name_taken", StoreReviews.ReadError("""{"code":"P0001","message":"name_taken"}"""));
        Assert.Null(StoreReviews.ReadError("<html>"));
    }

    [Fact]
    public void Problem_reports_are_cleaned()
    {
        string id = Guid.NewGuid().ToString();
        var report = Assert.Single(Feedback.Read($$"""[{"id":"{{id}}","body":"a\u202e\n{{new string('z', 3000)}}","contact":" ","version":"1.0.2","windows":"10\n0","at":"2026-12-27T10:00:00+00:00"},{"id":"x"},null]"""));
        Assert.Equal((null, "1.0.2", "10 0", Feedback.MaxText), (report.Contact, report.Version, report.Windows, report.Text.Length));
        Assert.StartsWith("a\nz", report.Text, StringComparison.Ordinal);
        Assert.Throws<System.Text.Json.JsonException>(() => Feedback.Read("null"));
    }

    [Fact]
    public async Task Installed_plugin_joins_the_running_island_and_leaves_it()
    {
        await using var host = new Masthead.Core.Modules.ModuleHost(new Masthead.Core.State.IslandStateMachine(new([])), a => a(), (_, _, _) => { });
        var switches = new Masthead.Core.Modules.ModuleSwitches(host, [], [], ["ornek"]);
        switches.Add(new("ornek", "Eski", () => throw new InvalidOperationException(), IsPlugin: true));
        switches.Add(new("ornek", "Yeni", () => throw new InvalidOperationException(), IsPlugin: true));
        Assert.Equal("Yeni", Assert.Single(switches.Choices).Name);
        Assert.False(switches.IsOn("ornek"));
        switches.Remove("ornek");
        Assert.Empty(switches.Choices);
        Assert.Empty(switches.EnabledPlugins); // Yeniden kurulursa kapalı gelir.
        var order = new Masthead.Core.State.ContentOrder([new("a", "1")]);
        order.Add([new("b", "1"), new("a", "1")]);
        Assert.Equal([new("a", "1"), new("b", "1")], order.Known);
    }

    [Fact]
    public void Plugin_settings_start_on_and_only_those_turned_off_are_saved()
    {
        var manifest = Masthead.Core.Plugins.PluginManifest.Parse("""
            {"id":"a","name":"A","api":1,"file":"a.dll","author":"Biri","description":"Ne yapar",
             "settings":[{"id":"sesli","name":"Sesli","note":"Not"},{"id":"sesli"},{"id":"../x"},null]}
            """, "a");
        Assert.Equal(("Biri", "Ne yapar"), (manifest.Author, manifest.Description));
        Assert.Equal(new("sesli", "Sesli", "Not"), Assert.Single(manifest.Settings));
        var options = new Masthead.Core.Plugins.PluginOptions();
        int changed = 0;
        options.Changed += () => changed++;
        Assert.True(options.IsOn("a", "sesli"));
        options.Set("a", "sesli", true);
        options.Set("a", "sesli", false);
        options.Set("ab", "sesli", false);
        var read = Masthead.Core.State.IslandSettings.Parse((Masthead.Core.State.IslandSettings.Empty with { PluginOptionsOff = options.Off }).Serialize())!;
        options = new(read.PluginOptionsOff);
        Assert.False(options.IsOn("a", "sesli"));
        options.Forget("a");
        Assert.Equal(["ab/sesli"], options.Off);
        Assert.Equal(2, changed);
    }
}
