using System.IO.Compression;
using System.Security.Cryptography;
using Masthead.Core.Languages;
using Masthead.Core.Plugins;

namespace Masthead.Core.Store;

/// <summary>
/// İndirilen eklenti paketi. Önce özeti listedekiyle karşılaştırılır, sonra bir ara klasöre açılır; yerine ancak
/// tamamı uygunsa konur.
/// </summary>
public static class PluginPackage
{
    private const int MaxFiles = 100;
    private const long MaxUnpacked = 100L * 1024 * 1024;

    /// <param name="target">Eklentinin klasörü; varsa silinip yeniden kurulur.</param>
    /// <returns>Klasörün özeti; kullanıcının onayladığı hâl budur.</returns>
    /// <exception cref="PluginException">Paket listedeki değil ya da güvenle açılamıyor. Klasör bırakılmaz.</exception>
    /// <exception cref="IOException"/>
    /// <exception cref="UnauthorizedAccessException"/>
    public static string Unpack(Stream package, StoreEntry entry, string target)
    {
        package.Position = 0;
        if (package.Length != entry.Size || !string.Equals(Convert.ToHexString(SHA256.HashData(package)), entry.Hash, StringComparison.OrdinalIgnoreCase))
            throw Refuse("the package isn't the one in the catalog");
        package.Position = 0;
        Delete(target);
        try
        {
            Extract(package, target);
            var manifest = PluginManifest.Parse(File.ReadAllText(Path.Combine(target, PluginManifest.FileName)), entry.Id);
            if (StoreCatalog.ReadVersion(manifest.Version) != entry.Version)
                throw Refuse($"it contains version {manifest.Version}, not {entry.Version}");
            if (!File.Exists(Path.Combine(target, manifest.File)))
                throw Refuse($"{manifest.File} is missing");
            using var files = new PluginFiles(target);
            return files.Hash;
        }
        catch (Exception e)
        {
            Delete(target);
            if (e is InvalidDataException or FileNotFoundException or DirectoryNotFoundException)
                throw Refuse(e.Message);
            throw;
        }
    }

    private static void Extract(Stream package, string target)
    {
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > MaxFiles)
            throw Refuse("it has too many files");
        string root = Directory.CreateDirectory(target).FullName;
        var buffer = new byte[81920];
        long total = 0;
        foreach (var item in zip.Entries)
        {
            if (!IsSafe(item.FullName))
                throw Refuse($"unsafe file name: {item.FullName}");
            string path = Path.Combine(root, item.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var from = item.Open();
            // Aynı ad iki kez varsa ikincisi hata verir.
            using var to = new FileStream(path, FileMode.CreateNew);
            // Paketin yazdığı boya güvenilmez, açılan sayılır.
            for (int read; (read = from.Read(buffer)) > 0;)
            {
                if ((total += read) > MaxUnpacked)
                    throw Refuse("it's too big when unpacked");
                to.Write(buffer, 0, read);
            }
        }
    }

    /// <summary>Yalnızca düz adlar ve alt klasörler: <c>..</c>, sürücü, akış ve Windows'un ayırdığı adlar geçmez.</summary>
    private static bool IsSafe(string name) =>
        name.Length is > 0 and <= 150 && name.Split('/').All(part => part.Length > 0 && !part.EndsWith('.') && !part.StartsWith('.')
            && part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') && !PluginManifest.IsDevice(part.Split('.')[0]));

    internal static void Delete(string folder)
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }

    private static PluginException Refuse(string reason) => new(Texts.Get("store.badPackage"), new InvalidDataException(reason));
}
