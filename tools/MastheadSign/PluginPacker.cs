using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Masthead.Core.Plugins;
using Masthead.Core.Store;

/// <summary>Builds the plugin packages and the catalog that lists them. Signing the catalog is done by the caller.</summary>
internal static class PluginPacker
{
    private sealed record Source(string? Id, string? Name, Dictionary<string, string?>? Names, string? Version, int Api, string? File, string? App,
        string? Author, string? Description, Dictionary<string, string?>? Descriptions, Page?[]? Pages);

    private sealed record Page(string? Glyph);

    /// <summary>The same content always gives the same package.</summary>
    private static readonly DateTimeOffset Time = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <param name="plugins">A folder with one folder per built plugin.</param>
    /// <param name="output">Where the packages go; the previous catalog is read from here.</param>
    /// <returns>The new catalog, or <c>null</c> if nothing changed.</returns>
    /// <exception cref="InvalidDataException">A plugin can't be published as it is.</exception>
    public static byte[]? Pack(string plugins, string output)
    {
        string catalogPath = Path.Combine(output, StoreCatalog.FileName);
        var before = File.Exists(catalogPath) ? JsonSerializer.Deserialize<StoreCatalog.Saved>(File.ReadAllBytes(catalogPath), StoreCatalog.Format) : null;
        Directory.CreateDirectory(output);
        var entries = new List<StoreCatalog.SavedEntry>();
        var packages = new Dictionary<string, byte[]>();
        foreach (string folder in Directory.EnumerateDirectories(plugins).Order(StringComparer.Ordinal))
        {
            string json = File.ReadAllText(Path.Combine(folder, PluginManifest.FileName));
            var source = JsonSerializer.Deserialize<Source>(json, StoreCatalog.Format)!;
            string id = Path.GetFileName(folder);
            PluginManifest.Parse(json, id);
            byte[] package = Zip(folder);
            string hash = Convert.ToHexStringLower(SHA256.HashData(package)), file = StoreCatalog.FileFor(id, source.Version);
            var old = before?.Plugins?.FirstOrDefault(p => p?.Id == id);
            if (old is not null && old.Version == source.Version && old.Sha256 != hash)
                throw new InvalidDataException($"{id} changed but its version is still {source.Version}. Raise the version in plugin.json.");
            entries.Add(new(id, source.Name, source.Names, source.Description, source.Descriptions, source.Author, source.Pages?.FirstOrDefault()?.Glyph,
                source.Version, source.Api, source.App, file, hash, package.Length));
            packages[file] = package;
        }

        byte[] same = Write(new(before?.Serial ?? 0, [.. entries]));
        if (before is not null && same.AsSpan().SequenceEqual(Write(before)))
            return null;
        byte[] catalog = Write(new((before?.Serial ?? 0) + 1, [.. entries]));
        Check(catalog, packages);
        foreach (var (file, package) in packages)
            File.WriteAllBytes(Path.Combine(output, file), package);
        foreach (string file in Directory.EnumerateFiles(output, "*.zip").Where(f => !packages.ContainsKey(Path.GetFileName(f))))
            File.Delete(file);
        return catalog;
    }

    private static byte[] Write(StoreCatalog.Saved catalog) => JsonSerializer.SerializeToUtf8Bytes(catalog, StoreCatalog.Format);

    /// <summary>What Masthead itself would refuse must not be published.</summary>
    private static void Check(byte[] catalog, Dictionary<string, byte[]> packages)
    {
        var read = StoreCatalog.Parse(System.Text.Encoding.UTF8.GetString(catalog));
        if (read is null || read.Plugins.Count != packages.Count)
            throw new InvalidDataException("Masthead couldn't read every plugin in the catalog. Check the id, version (1.2 or 1.2.3) and size.");
        string trial = Directory.CreateTempSubdirectory("masthead-pack").FullName;
        try
        {
            foreach (var entry in read.Plugins)
            {
                using var package = new MemoryStream(packages[entry.File]);
                PluginPackage.Unpack(package, entry, Path.Combine(trial, entry.Id));
            }
        }
        catch (PluginException e)
        {
            throw new InvalidDataException(e.InnerException?.Message ?? e.Message, e);
        }
        finally
        {
            Directory.Delete(trial, recursive: true);
        }
    }

    private static byte[] Zip(string folder)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                if (Path.GetExtension(file) is ".pdb")
                    continue;
                var item = zip.CreateEntry(Path.GetRelativePath(folder, file).Replace('\\', '/'), CompressionLevel.SmallestSize);
                item.LastWriteTime = Time;
                using var to = item.Open();
                to.Write(File.ReadAllBytes(file));
            }
        }
        return stream.ToArray();
    }
}
