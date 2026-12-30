using System.Runtime.CompilerServices;
using System.Text.Json;
using Masthead.Core.Plugins;

namespace Masthead.Tests;

/// <summary>Depodaki <c>plugin.json</c> dosyaları: adanın sessizce atacağı hiçbir şey yazılmamış olmalı.</summary>
public class PluginManifestFileTests
{
    public static TheoryData<string> Plugins() => [.. Directory.GetDirectories(Root())
        .Where(d => File.Exists(Path.Combine(d, "plugin.json"))).Select(d => Path.GetFileName(d))];

    [Theory]
    [MemberData(nameof(Plugins))]
    public void Everything_declared_is_read(string plugin)
    {
        string json = File.ReadAllText(Path.Combine(Root(), plugin, "plugin.json"));
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string id = root.GetProperty("id").GetString()!;
        var manifest = PluginManifest.Parse(json, id);

        Assert.Equal(Ids(root, "settings"), manifest.Settings.Select(s => s.Id));
        Assert.Equal(Ids(root, "groups"), manifest.Groups.Select(g => g.Id));
        Assert.Equal(Ids(root, "overlays"), manifest.Overlays.Select(o => o.Id));
        // Bilinmeyen bölüm adı null okunur; o ayar yanlış sayfada görünürdü.
        Assert.All(manifest.Settings, s => Assert.NotNull(s.Group));
        Assert.All(manifest.Overlays, o => Assert.NotNull(o.Group));
        Assert.All(manifest.Groups, g => Assert.Contains(manifest.Settings, s => s.Group == g.Id));
        // Eski ada bölümleri ve kapalı başlayan ayarları bilmez.
        Assert.True(Version.Parse(root.GetProperty("app").GetString()!) >= new Version(1, 0, 4));
    }

    /// <summary>Ada, DLL'de birden çok modül bulursa eklentiyi hiç açmaz.</summary>
    [Theory]
    [MemberData(nameof(Plugins))]
    public void There_is_exactly_one_module(string plugin)
    {
        string folder = Path.Combine(Root(), plugin);
        var code = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(folder, f).StartsWith("obj", StringComparison.Ordinal)).Select(File.ReadAllText);
        Assert.Single(code.SelectMany(c => System.Text.RegularExpressions.Regex.Matches(c, @":\s*(\w+,\s*)*IIslandModule\b")));
    }

    private static string[] Ids(JsonElement root, string list) =>
        root.TryGetProperty(list, out var items) ? [.. items.EnumerateArray().Select(i => i.GetProperty("id").GetString()!)] : [];

    private static string Root([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "../../src/Plugins");
}
