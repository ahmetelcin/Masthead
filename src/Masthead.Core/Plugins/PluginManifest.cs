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
    private const int MaxId = 40, MaxText = 60, MaxPages = 8;

    private sealed record Saved(string? Id, string? Name, string? Version, int Api, string? File, SavedPage?[]? Pages);

    private sealed record SavedPage(string? Id, string? Name, string? Glyph);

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
        if (saved.Id is not { Length: > 0 and <= MaxId } id || !id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
            throw new PluginException(Texts.Get("plugin.idLetters"));
        if (id != folder)
            throw new PluginException(Texts.Format("plugin.idFolder", ("id", id)));
        // Klasörün dışındaki bir dosya gösterilemesin.
        if (saved.File is not { } file || file != Path.GetFileName(file) || !file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            throw new PluginException(Texts.Get("plugin.file"));
        var pages = (saved.Pages ?? []).OfType<SavedPage>().Where(p => !string.IsNullOrWhiteSpace(p.Id)).DistinctBy(p => p.Id).Take(MaxPages);
        string name = Text(saved.Name) ?? id;
        return new PluginManifest(id, name, Text(saved.Version) ?? "?", file,
            [.. pages.Select(p => new PluginPage(new ContentKey(id, p.Id!), Text(p.Name) ?? name, Text(p.Glyph)))]);
    }

    private static string? Text(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Length > MaxText ? text[..MaxText] : text;
}

/// <param name="Glyph">Segoe Fluent Icons yazı tipindeki simge.</param>
public sealed record PluginPage(ContentKey Key, string Name, string? Glyph);

/// <summary>Eklenti yüklenemedi; ileti kullanıcıya gösterilebilir.</summary>
public sealed class PluginException(string message, Exception? inner = null) : Exception(message, inner);
