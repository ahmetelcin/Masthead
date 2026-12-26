using System.Text.Json;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Plugins;

/// <summary>Eklentinin <c>plugin.json</c> dosyası. DLL yüklenmeden önce okunur.</summary>
/// <param name="Id">Klasörünün adı ve modülünün kimliği.</param>
/// <param name="File">Aynı klasördeki DLL.</param>
/// <param name="Pages">Ayarlarda ve büyük menüde görünecek sayfaları.</param>
public sealed record PluginManifest(string Id, string Name, string Version, string File, IReadOnlyList<PluginPage> Pages)
{
    /// <summary>Eklentilerin kullandığı türler uyumsuz değişince artar; eski eklenti yüklenmez.</summary>
    public const int CurrentApi = 1;
    public const string FileName = "plugin.json";
    private const int MaxId = 40, MaxText = 60, MaxDescription = 200, MaxPages = 8, MaxSettings = 12;

    public string? Author { get; init; }

    public string? Description { get; init; }

    /// <summary>Kullanıcının eklentinin sayfasında açıp kapatabildikleri.</summary>
    public IReadOnlyList<PluginSetting> Settings { get; init; } = [];

    private sealed record Saved(string? Id, string? Name, string? Version, int Api, string? File, SavedPage?[]? Pages, Dictionary<string, string?>? Names,
        string? Author, string? Description, Dictionary<string, string?>? Descriptions, SavedSetting?[]? Settings);

    private sealed record SavedSetting(string? Id, string? Name, Dictionary<string, string?>? Names, string? Note, Dictionary<string, string?>? Notes);

    private sealed record SavedPage(string? Id, string? Name, string? Glyph, Dictionary<string, string?>? Names);

    /// <param name="folder">Eklentinin klasör adı.</param>
    /// <exception cref="PluginException">Dosya bozuk, eksik veya başka sürüm için.</exception>
    public static PluginManifest Parse(string json, string folder)
    {
        Saved? saved;
        try
        {
            saved = JsonSerializer.Deserialize<Saved>(json, JsonSerializerOptions.Web);
        }
        catch (JsonException e)
        {
            throw new PluginException(Texts.Get("plugin.unreadable"), e);
        }
        if (saved is null)
            throw new PluginException(Texts.Get("plugin.empty"));
        if (saved.Api != CurrentApi)
            throw new PluginException(Texts.Format("plugin.api", ("api", saved.Api), ("own", CurrentApi)));
        if (saved.Id is not { } id || !IsId(id))
            throw new PluginException(Texts.Get("plugin.idLetters"));
        if (id != folder)
            throw new PluginException(Texts.Format("plugin.idFolder", ("id", id)));
        // Klasörün dışındaki bir dosya gösterilemesin.
        if (saved.File is not { } file || file != Path.GetFileName(file) || !file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            throw new PluginException(Texts.Get("plugin.file"));
        var pages = (saved.Pages ?? []).OfType<SavedPage>().Where(p => !string.IsNullOrWhiteSpace(p.Id)).DistinctBy(p => p.Id).Take(MaxPages);
        string name = Named(saved.Names, saved.Name) ?? id;
        return new PluginManifest(id, name, Text(saved.Version) ?? "?", file,
            [.. pages.Select(p => new PluginPage(new ContentKey(id, p.Id!), Named(p.Names, p.Name) ?? name, Text(p.Glyph)))])
        {
            Author = Text(saved.Author),
            Description = Named(saved.Descriptions, saved.Description, MaxDescription),
            Settings = [.. (saved.Settings ?? []).OfType<SavedSetting>().Where(s => s.Id is not null && IsId(s.Id)).DistinctBy(s => s.Id).Take(MaxSettings)
                .Select(s => new PluginSetting(s.Id!, Named(s.Names, s.Name) ?? s.Id!, Named(s.Notes, s.Note, MaxDescription)))],
        };
    }

    /// <summary>Klasör ve dosya adı olarak da güvenlidir.</summary>
    public static bool IsId(string id) => id.Length is > 0 and <= MaxId && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-') && !IsDevice(id);

    /// <summary>Windows'un ayırdığı ad; dosya olarak açılamaz.</summary>
    internal static bool IsDevice(string name) => name.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL"
        || name.Length == 4 && char.IsAsciiDigit(name[3]) && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase));

    /// <summary><c>"names": { "tr": "İndirmeler" }</c>: seçili dilde ad yoksa <c>name</c>.</summary>
    private static string? Named(Dictionary<string, string?>? names, string? name, int max = MaxText) => Text(names?.GetValueOrDefault(Language.Code), max) ?? Text(name, max);

    private static string? Text(string? text, int max = MaxText) => string.IsNullOrWhiteSpace(text) ? null : text.Length > max ? text[..max] : text;
}

/// <param name="Glyph">Segoe Fluent Icons yazı tipindeki simge.</param>
public sealed record PluginPage(ContentKey Key, string Name, string? Glyph);

/// <param name="Note">Ne yaptığının kısa açıklaması.</param>
public sealed record PluginSetting(string Id, string Name, string? Note);

/// <summary>Eklenti yüklenemedi; ileti kullanıcıya gösterilebilir.</summary>
public sealed class PluginException(string message, Exception? inner = null) : Exception(message, inner);
