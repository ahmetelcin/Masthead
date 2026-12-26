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
}
