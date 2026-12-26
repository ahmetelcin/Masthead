using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Masthead.Core.Languages;

/// <summary>
/// Bir DLL'in içindeki dil dosyaları: her dil için bir <c>klasör/kod.json</c>. Eklentiler kendi dosyalarını taşır.
/// </summary>
/// <param name="folder">Adanınki <c>texts</c>, eklentininki projesinin adı.</param>
public sealed class TextSet(Assembly assembly, string folder = "texts")
{
    private readonly string _folder = folder + "/";
    private const string Extension = ".json", One = ".one";

    private readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> _read = new(StringComparer.Ordinal);

    public IEnumerable<string> Codes => assembly.GetManifestResourceNames()
        .Where(n => n.StartsWith(_folder, StringComparison.Ordinal) && n.EndsWith(Extension, StringComparison.Ordinal))
        .Select(n => n[_folder.Length..^Extension.Length]).Order(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, string> Read(string code) => _read.GetOrAdd(code, c =>
    {
        using var stream = assembly.GetManifestResourceStream(_folder + c + Extension);
        return stream is null ? new Dictionary<string, string>() : JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    });

    /// <returns>Seçili dilde yoksa İngilizcesi; o da yoksa anahtarın kendisi.</returns>
    public string Get(string key) => Find(key) ?? key;

    /// <summary>Metindeki <c>{ad}</c> yerlerini doldurur.</summary>
    public string Format(string key, params ReadOnlySpan<(string Name, object? Value)> values) => Fill(Get(key), values);

    /// <summary><c>{count}</c> yerini doldurur. Tekili ayrı olan dilde 1 için <c>anahtar.one</c> kullanılır.</summary>
    public string Count(string key, int count) =>
        Fill((count == 1 && (Read(Language.Code).ContainsKey(key) ? Read(Language.Code) : Read(Language.Fallback)).TryGetValue(key + One, out var one) ? one : null) ?? Get(key), [("count", count.ToString("N0", Language.Culture))]);

    private string? Find(string key) => Read(Language.Code).TryGetValue(key, out var text) || Read(Language.Fallback).TryGetValue(key, out text) ? text : null;

    /// <summary>Tek geçişte doldurulur: şarkı adındaki "{count}" metnin parçası olarak kalır.</summary>
    private static string Fill(string text, ReadOnlySpan<(string Name, object? Value)> values)
    {
        var filled = new StringBuilder(text.Length + 16);
        int at = 0;
        while (text.IndexOf('{', at) is >= 0 and var open && text.IndexOf('}', open) is > 0 and var close)
        {
            filled.Append(text, at, open - at);
            string name = text[(open + 1)..close];
            object? value = "{" + name + "}";
            foreach (var given in values)
            {
                if (given.Name == name)
                    value = given.Value;
            }
            filled.Append(value is IFormattable number ? number.ToString(null, Language.Culture) : value);
            at = close + 1;
        }
        return filled.Append(text, at, text.Length - at).ToString();
    }
}

/// <summary>Adanın kendi metinleri: Core ve uygulama aynı dosyaları kullanır.</summary>
public static class Texts
{
    public static TextSet Set { get; } = new(typeof(Texts).Assembly);

    public static string Get(string key) => Set.Get(key);

    public static string Format(string key, params ReadOnlySpan<(string Name, object? Value)> values) => Set.Format(key, values);

    public static string Count(string key, int count) => Set.Count(key, count);
}
