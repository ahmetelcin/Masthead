using System.Text.Json;
using System.Text.Json.Serialization;
using Masthead.Core.Languages;
using Masthead.Core.Plugins;

namespace Masthead.Core.Store;

/// <summary>Mağazadaki bir eklenti.</summary>
/// <param name="File">Paketin adı; listeyle aynı yerdedir.</param>
/// <param name="Hash">Paketin SHA-256 özeti. Liste imzalı olduğu için paketi de bağlar.</param>
public sealed record StoreEntry(string Id, string Name, string Description, string Author, Version Version, string File, string Hash, long Size)
{
    /// <summary>Bu eklentiyi çalıştırabilen en eski ada.</summary>
    public Version MinApp { get; init; } = new(1, 0, 0);

    /// <summary>Bu eklentinin beklediği tür sürümü; <see cref="PluginManifest.CurrentApi"/>.</summary>
    public int Api { get; init; }

    public string? Glyph { get; init; }

    public bool Fits(Version app) => Api == PluginManifest.CurrentApi && app >= MinApp;
}

/// <summary>
/// İmzalı eklenti listesi (<c>catalog.json</c>). İmza bu okunmadan önce doğrulanmış olmalı.
/// </summary>
/// <param name="Serial">Her yayında artar: eski, imzası geçerli bir liste yeniden sunulamasın.</param>
public sealed record StoreCatalog(long Serial, IReadOnlyList<StoreEntry> Plugins)
{
    public const string FileName = "catalog.json";
    /// <summary>Uygulamanın indirdiği: ilk satırı imza, kalanı listenin kendisi. Tek dosya olunca biri yeni biri eski gelemez.</summary>
    public const string SignedName = "catalog.signed";
    public const int MaxSigned = 1024 * 1024;
    /// <summary>Paketin en büyük boyu.</summary>
    public const long MaxPackage = 20L * 1024 * 1024;
    private const int MaxPlugins = 500, MaxName = 60, MaxDescription = 300;

    /// <summary>Dosyadaki hâli; imza aracı da bunu yazar.</summary>
    public sealed record Saved(long Serial, SavedEntry?[]? Plugins);

    public sealed record SavedEntry(string? Id, string? Name, Dictionary<string, string?>? Names, string? Description, Dictionary<string, string?>? Descriptions,
        string? Author, string? Glyph, string? Version, int Api, string? App, string? File, string? Sha256, long Size);

    public static JsonSerializerOptions Format { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Anlaşılmayan satır atlanır: yeni bir alan eski adada bütün mağazayı kapatmasın.</summary>
    /// <returns>Dosyanın kendisi bozuksa <c>null</c>.</returns>
    public static StoreCatalog? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Saved>(json, Format) is { Serial: > 0 } saved
                ? new StoreCatalog(saved.Serial, [.. (saved.Plugins ?? []).Take(MaxPlugins).Select(Read).OfType<StoreEntry>().DistinctBy(p => p.Id)])
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static StoreEntry? Read(SavedEntry? saved)
    {
        if (saved is not { Id: { } id, Sha256: { Length: 64 } hash, File: { } file } || !PluginManifest.IsId(id) || !hash.All(char.IsAsciiHexDigit)
            || file != FileFor(id, saved.Version) || saved.Size is <= 0 or > MaxPackage
            || ReadVersion(saved.Version) is not { } version || ReadVersion(saved.App ?? "1.0") is not { } app)
            return null;
        return new StoreEntry(id, Text(saved.Names, saved.Name, MaxName) ?? id, Text(saved.Descriptions, saved.Description, MaxDescription) ?? "",
            Text(null, saved.Author, MaxName) ?? "", version, file, hash, saved.Size) { MinApp = app, Api = saved.Api, Glyph = Text(null, saved.Glyph, 2) };
    }

    /// <summary>Paketin adı kimlikten kurulur: liste başka bir adrese yönlendiremez.</summary>
    public static string FileFor(string id, string? version) => $"{id}-{version}.zip";

    /// <returns>Yalnızca <c>1.2</c> veya <c>1.2.3</c>.</returns>
    public static Version? ReadVersion(string? text) =>
        text is { Length: <= 20 } && text.All(c => char.IsAsciiDigit(c) || c == '.') && Version.TryParse(text, out var v) && v.Revision < 0
            ? new Version(v.Major, v.Minor, Math.Max(v.Build, 0)) : null;

    private static string? Text(Dictionary<string, string?>? texts, string? text, int max)
    {
        string? found = texts?.GetValueOrDefault(Language.Code) is { } own && !string.IsNullOrWhiteSpace(own) ? own : text;
        return string.IsNullOrWhiteSpace(found) ? null : found.Length > max ? found[..max] : found;
    }
}
