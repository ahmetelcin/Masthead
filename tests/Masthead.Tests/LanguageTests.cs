using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.Tests;

/// <summary>Dil bütün testlerde ortaktır; onu değiştirenler ötekilerle aynı anda çalışmaz.</summary>
[CollectionDefinition("language", DisableParallelization = true)]
public sealed class LanguageCollection;

/// <summary>Dil dosyalarının eksiğini ve kodda yanlış yazılan anahtarı derleyici yakalamaz, bunlar yakalar.</summary>
[Collection("language")]
public sealed partial class LanguageTests : IDisposable
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB"), Turkish = CultureInfo.GetCultureInfo("tr-TR"), German = CultureInfo.GetCultureInfo("de-DE");

    public LanguageTests() => Language.Use("en", English, English);

    public void Dispose() => UseTurkish();

    /// <summary>Öteki testler Türkçe metinleri bekler.</summary>
    [ModuleInitializer]
    internal static void UseTurkish() => Language.Use("tr", Turkish, Turkish);

    private static string Languages([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src/Masthead.Core/Languages"));

    private static string[] Names(string text) => [.. Placeholder().Matches(text).Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal)];

    [Fact]
    public void Every_language_has_the_same_texts_and_placeholders()
    {
        var english = Texts.Set.Read("en");
        foreach (string code in Texts.Set.Codes)
        {
            var texts = Texts.Set.Read(code);
            // Tekil biçim her dilde gerekmez.
            Assert.Equal(english.Keys.Where(k => !k.EndsWith(".one", StringComparison.Ordinal)).Order(StringComparer.Ordinal), texts.Keys.Where(k => !k.EndsWith(".one", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
            Assert.All(texts, t => Assert.False(string.IsNullOrWhiteSpace(t.Value), $"{code}: {t.Key} boş"));
            Assert.All(texts.Where(t => english.ContainsKey(t.Key)), t => Assert.True(Names(english[t.Key]).SequenceEqual(Names(t.Value)), $"{code}: {t.Key} yer tutucuları farklı"));
        }
    }

    [Fact]
    public void No_text_is_written_twice()
    {
        foreach (string file in Directory.GetFiles(Languages(), "*.json"))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            Assert.Empty(doc.RootElement.EnumerateObject().GroupBy(p => p.Name).Where(g => g.Count() > 1).Select(g => $"{Path.GetFileName(file)}: {g.Key}"));
        }
    }

    /// <summary>Kodda <c>Texts.Get($"tone.{id}")</c> gibi başı belli olan anahtarlar, o başla başlayan metinleri kullanır.</summary>
    [Fact]
    public void Code_and_files_use_the_same_keys()
    {
        var english = Texts.Set.Read("en");
        var used = new HashSet<string> { "language.name" };
        var wrong = new List<string>();
        foreach (string file in new[] { "../../Masthead.Core", "../../Masthead.App" }.SelectMany(d => Directory.GetFiles(Path.Combine(Languages(), d), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            foreach (Match call in Call().Matches(File.ReadAllText(file)))
            {
                string key = call.Groups[3].Value;
                bool prefix = call.Groups[2].Value == "$";
                string start = prefix ? key[..key.IndexOf('{', StringComparison.Ordinal)] : key;
                string[] found = [.. english.Keys.Where(k => prefix ? k.StartsWith(start, StringComparison.Ordinal) : k == key || k == key + ".one")];
                if (found.Length == 0)
                    wrong.Add($"{Path.GetFileName(file)}: {key}");
                used.UnionWith(found);
            }
        }
        Assert.Empty(wrong);
        Assert.Empty(english.Keys.Except(used));
    }

    [Theory]
    [InlineData(null, "tr-TR", "tr")]
    [InlineData(null, "de-DE", "en")]
    [InlineData("en", "tr-TR", "en")]
    [InlineData("tr", "en-US", "tr")]
    [InlineData("yok", "tr-TR", "tr")]
    public void Choice_comes_first_then_windows_then_english(string? choice, string windows, string expected)
    {
        var culture = CultureInfo.GetCultureInfo(windows);
        Language.Use(choice, culture, culture);
        Assert.Equal(expected, Language.Code);
        Assert.Equal(expected, Language.Culture.TwoLetterISOLanguageName);
    }

    [Fact]
    public void Region_is_kept_when_it_matches_the_language()
    {
        Language.Use(null, CultureInfo.GetCultureInfo("en-US"), English);
        Assert.Equal("en-GB", Language.Culture.Name);
        Language.Use("en", German, German);
        Assert.Equal("en-US", Language.Culture.Name);
    }

    [Fact]
    public void Placeholders_are_filled_once_and_missing_texts_stay_readable()
    {
        var texts = new TextSet(typeof(LanguageTests).Assembly);
        Assert.Equal("{b} ile 1.5", texts.Format("test.two", ("a", "{b}"), ("b", 1.5)));
        Assert.Equal("1 dosya", texts.Count("test.files", 1));
        Assert.Equal("2000 dosyalar", texts.Count("test.files", 2000));
        Assert.Equal("olmayan.metin", texts.Get("olmayan.metin"));
        Language.Use("tr", Turkish, Turkish);
        Assert.Equal("{b} - 1,5", texts.Format("test.two", ("a", "{b}"), ("b", 1.5)));
        Assert.Equal("yalnızca İngilizcede", texts.Get("test.fallback"));
        Assert.Equal("1 türkçe", texts.Count("test.files", 1));
    }

    [Fact]
    public void Choice_is_saved()
    {
        Assert.Equal("en", IslandSettings.Parse((IslandSettings.Empty with { Language = "en" }).Serialize())!.Language);
        Assert.Null(IslandSettings.Parse(IslandSettings.Empty.Serialize())!.Language);
    }

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\bTexts\.(Get|Format|Count)\((\$?)""([^""]+)""")]
    private static partial Regex Call();
}
