using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Masthead.Core.Audio;
using Masthead.Core.Calendar;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Notifications;
using Masthead.Core.Plugins;
using Masthead.Core.Power;
using Masthead.Core.State;
using Masthead.Core.Timers;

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

    /// <summary>Adanın ve eklentilerin metinleri; her biri yalnızca kendi kodunda kullanılır.</summary>
    public static TheoryData<string> Sets => ["texts", "Masthead.GHelper", "Masthead.SteelSeries", "Masthead.Steam", "Masthead.Taskbar", "Masthead.ClaudeCode", "Masthead.Cs2", "Masthead.Performance", "Masthead.Lol", "Masthead.Epic", "Masthead.Games"];

    private static TextSet Set(string name) => name == "texts" ? Texts.Set : new TextSet(typeof(LanguageTests).Assembly, name);

    private static string Files(string set) => set == "texts" ? Languages() : Path.Combine(Languages(), "../../Plugins", set, "Languages");

    private static IEnumerable<string> Code(string set) => (set == "texts" ? ["../../Masthead.Core", "../../Masthead.App"] : new[] { "../../Plugins/" + set })
        .SelectMany(d => Directory.GetFiles(Path.Combine(Languages(), d), "*.cs", SearchOption.AllDirectories))
        .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal));

    [Theory]
    [MemberData(nameof(Sets))]
    public void Every_language_has_the_same_texts_and_placeholders(string set)
    {
        var english = Set(set).Read("en");
        Assert.Equal(Texts.Set.Codes, Set(set).Codes);
        foreach (string code in Set(set).Codes)
        {
            var texts = Set(set).Read(code);
            // Tekil biçim her dilde gerekmez.
            Assert.Equal(english.Keys.Where(k => !k.EndsWith(".one", StringComparison.Ordinal)).Order(StringComparer.Ordinal), texts.Keys.Where(k => !k.EndsWith(".one", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
            Assert.All(texts, t => Assert.False(string.IsNullOrWhiteSpace(t.Value), $"{code}: {t.Key} boş"));
            Assert.All(texts.Where(t => english.ContainsKey(t.Key)), t => Assert.True(Names(english[t.Key]).SequenceEqual(Names(t.Value)), $"{code}: {t.Key} yer tutucuları farklı"));
        }
    }

    [Theory]
    [MemberData(nameof(Sets))]
    public void No_text_is_written_twice(string set)
    {
        foreach (string file in Directory.GetFiles(Files(set), "*.json"))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            Assert.Empty(doc.RootElement.EnumerateObject().GroupBy(p => p.Name).Where(g => g.Count() > 1).Select(g => $"{Path.GetFileName(file)}: {g.Key}"));
        }
    }

    /// <summary>Kodda <c>Texts.Get($"tone.{id}")</c> gibi başı belli olan anahtarlar, o başla başlayan metinleri kullanır.</summary>
    [Theory]
    [MemberData(nameof(Sets))]
    public void Code_and_files_use_the_same_keys(string set)
    {
        var english = Set(set).Read("en");
        var used = new HashSet<string> { "language.name" };
        var wrong = new List<string>();
        foreach (string file in Code(set))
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

    /// <summary>Türkçe harfli metin kodda kalmasın, log satırlarında da. Etkinlik yazısının ve tek kullanımlık kodun sözcükleriyle deneme içeriği hariç.</summary>
    [Theory]
    [MemberData(nameof(Sets))]
    public void No_Turkish_text_is_left_in_code(string set)
    {
        string[] skipped = ["EventEntry.cs", "OneTimeCode.cs", "TestModule.cs"];
        var left = Code(set).Where(f => !skipped.Contains(Path.GetFileName(f)))
            .SelectMany(f => File.ReadLines(f).Select(line => (File: Path.GetFileName(f), Line: Comment().Replace(line, ""))))
            .Where(l => TurkishText().IsMatch(l.Line));
        Assert.Empty(left.Select(l => $"{l.File}: {l.Line.Trim()}"));
    }

    [Fact]
    public void Plugins_speak_English()
    {
        var sonar = new Masthead.SteelSeries.EarbudBattery(80, null);
        Assert.Equal("L 80% · R in case", Masthead.SteelSeries.EarbudContent.Build(sonar)!.Rows![0].Note);
        Assert.Equal("Silent", Masthead.GHelper.GHelperConfig.Parse("""{"performance_mode":2}""")!.ModeName);
        Assert.Equal("fan 2400 rpm", Masthead.GHelper.AsusContent.Build(null, new(60, null, false, 2400, null), false)!.Rows![0].Note);
        Assert.Equal("50% · 0.5 / 1.0 GB", new Masthead.Steam.SteamManifest("Oyun", 1L << 30, 1L << 29, 0, 0).ToItem(1, default) is { } item ? Masthead.Progress.ProgressItem.Build([item], n => "")!.Text : null);
    }

    [Fact]
    public void Plugin_names_follow_the_language()
    {
        const string json = """{"id":"a","name":"Downloads","names":{"tr":"İndirmeler"},"version":"1","api":1,"file":"a.dll","pages":[{"id":"p","name":"Page","names":{"tr":"Sayfa"}},{"id":"q"}]}""";
        string[] Read() => PluginManifest.Parse(json, "a") is var m ? [m.Name, .. m.Pages.Select(p => p.Name)] : [];
        Assert.Equal(["Downloads", "Page", "Downloads"], Read());
        UseTurkish();
        Assert.Equal(["İndirmeler", "Sayfa", "İndirmeler"], Read());
    }

    /// <summary>Anahtarı bir kimlikten kurulanların hepsinin metni olmalı.</summary>
    [Fact]
    public void Every_slot_and_tone_has_a_name()
    {
        Assert.All(Enum.GetValues<ClosedSlot>(), s => Assert.DoesNotContain("slot.", ClosedSlots.Name(s), StringComparison.Ordinal));
        Assert.All(NoticeTone.All, t => Assert.DoesNotContain("tone.", t.Name, StringComparison.Ordinal));
    }

    [Fact]
    public void Island_speaks_English()
    {
        var evening = new DateTimeOffset(new DateTime(2026, 12, 26, 19, 0, 0, DateTimeKind.Local));
        Assert.Equal("80%", VolumeContent.Build(new VolumeState("Speakers", 0.8, false)).Facts![0].Text);
        Assert.Equal("On battery, 2 h 5 min left", BatteryContent.Describe(new LaptopBattery(50, PowerState.OnBattery, new TimeSpan(2, 5, 0))));
        Assert.Equal("1 h 30 min", TimerContent.Describe(TimeSpan.FromMinutes(90)));
        Assert.Equal("2 min 5 sec", TimerContent.Describe(new TimeSpan(0, 2, 5)));
        Assert.Equal(["now", "5 min", "3 h", "1 day", "2 days"], new[] { 0.5, 5, 180, 1500, 2900 }.Select(m => Phrases.Ago(TimeSpan.FromMinutes(m))));
        // İpucundaki örnekler anlaşılmalı.
        Assert.Equal(TimeSpan.FromSeconds(45), TimerState.ParseLength("45 sec"));
        Assert.Equal(TimeSpan.FromHours(2), TimerState.ParseLength("2 h"));
        Assert.Equal(TimeSpan.FromMinutes(75), TimerState.ParseLength("1 hour 15 minutes"));

        Language.Use("en", CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo("en-US"));
        var today = DateOnly.FromDateTime(evening.LocalDateTime);
        var calendar = CalendarContent.Build([], today, today, evening).Calendar!;
        Assert.Equal(("December 2026", "Today · Saturday, December 26", "No events"), (calendar.Month, calendar.DayTitle, calendar.Empty));
        Assert.Equal("In 1 minute · 19:01", CalendarContent.Soon(new CalendarEvent("a", "Match", evening.AddMinutes(1), evening.AddMinutes(90), false), 1, evening).Text);
    }

    /// <summary>26 Aralık 2026 cumartesi, saat 14:00; takvimde ayın 30'u seçili.</summary>
    [Theory]
    [InlineData("tomorrow 19:30 match", "Match 27.12 19:30 60")]
    [InlineData("dinner tomorrow at 7:30pm", "Dinner 27.12 19:30 60")]
    [InlineData("7:30 PM interview", "Interview 30.12 19:30 60")]
    [InlineData("meeting from 3pm to 4:30pm", "Meeting 30.12 15:00 90")]
    [InlineData("3-4pm call", "Call 30.12 15:00 60")]
    [InlineData("11-1pm lunch", "Lunch 30.12 11:00 120")]
    [InlineData("11pm-1am shift", "Shift 30.12 23:00 120")]
    [InlineData("12am launch", "Launch 30.12 00:00 60")]
    [InlineData("dentist on FRIDAY at 9", "Dentist 01.01 09:00 60")]
    [InlineData("on monday gym", "Gym 28.12 day")]
    [InlineData("fri 3pm dentist", "Dentist 01.01 15:00 60")]
    [InlineData("december 28 birthday", "Birthday 28.12 day")]
    [InlineData("trip on 28th dec", "Trip 28.12 day")]
    [InlineData("12/28 party", "Party 28.12 day")]
    [InlineData("28/12 party", "Party 28.12 day")]
    [InlineData("28.12 party", "Party 28.12 day")]
    [InlineData("tonight 8pm movie", "Movie 26.12 20:00 60")]
    [InlineData("yarın 15:00 dişçi", "Dişçi 27.12 15:00 60")]
    [InlineData("buy 3 eggs", "Buy 3 eggs 30.12 day")]
    [InlineData("weekly friday review", "Weekly friday review 30.12 day")]
    [InlineData("13pm test", "13pm test 30.12 day")]
    public void Events_can_be_written_in_English(string text, string expected)
    {
        Language.Use("en", CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo("en-US"));
        var e = EventEntry.Parse(text, new(2026, 12, 30), new(2026, 12, 26, 14, 0, 0), "x")!;
        string time = e.AllDay ? "day" : string.Create(CultureInfo.InvariantCulture, $"{e.Start:HH:mm} {(e.End - e.Start).TotalMinutes}");
        Assert.Equal(expected, $"{e.Title} {e.Start.ToString("dd.MM", CultureInfo.InvariantCulture)} {time}");
    }

    [Fact]
    public void English_words_work_in_the_Turkish_interface_without_breaking_Turkish_ones()
    {
        UseTurkish();
        CalendarEvent Read(string text) => EventEntry.Parse(text, new(2026, 12, 30), new(2026, 12, 26, 14, 0, 0), "x")!;
        Assert.Equal(("Match", 27), (Read("tomorrow 7pm match").Title, Read("tomorrow 7pm match").Start.Day));
        Assert.Equal("Araba sat", Read("araba sat").Title);
        Assert.Equal(1, Read("1/2 toplantı").Start.Day);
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
        Assert.Equal("2,000 dosyalar", texts.Count("test.files", 2000));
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

    [GeneratedRegex(@"^\s*//.*|\s//\s.*")]
    private static partial Regex Comment();

    [GeneratedRegex(@"""[^""]*[çğıöşüÇĞİÖŞÜ][^""]*""")]
    private static partial Regex TurkishText();

    [GeneratedRegex(@"\bTexts\.(Get|Format|Count)\((\$?)""([^""]+)""")]
    private static partial Regex Call();
}
