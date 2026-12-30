using System.Text.Json;
using System.Text.Json.Serialization;

namespace Masthead.Cs2;

/// <summary>Son maçlar, en yenisi başta, <c>matches.json</c> dosyasında.</summary>
public sealed class MatchStore
{
    public const string FileName = "matches.json";
    public const int Max = 50;
    private const long MaxBytes = 1 << 20;

    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly string _folder;
    private List<MatchEntry> _matches;

    public MatchStore(string folder)
    {
        _folder = folder;
        _matches = Load(Path.Combine(folder, FileName));
    }

    public IReadOnlyList<MatchEntry> Matches => _matches;

    /// <returns>Aynısı zaten varsa <c>false</c>: kendi tekrar kaydını izlemek ikinci kez yazdırmasın.</returns>
    public bool Add(MatchEntry entry)
    {
        if (_matches.Any(m => m with { At = entry.At, Seconds = entry.Seconds } == entry))
            return false;
        _matches.Insert(0, entry);
        if (_matches.Count > Max)
            _matches.RemoveRange(Max, _matches.Count - Max);
        return true;
    }

    public void Clear() => _matches = [];

    /// <summary>Yarım kalan yazma eskisini bozmasın diye önce geçici dosyaya.</summary>
    public void Save()
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, FileName), temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(_matches, Json));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Sondan geriye aynı sonucun sayısı. Yarıda bırakılanlar atlanır, beraberlik seriyi bitirir.</summary>
    public static (MatchResult Result, int Count) Streak(IEnumerable<MatchEntry> matches)
    {
        var decided = matches.Where(m => m.Result != MatchResult.Left).Select(m => m.Result).ToArray();
        if (decided is not [var last and not MatchResult.Draw, ..])
            return (MatchResult.Draw, 0);
        return (last, decided.TakeWhile(r => r == last).Count());
    }

    private static List<MatchEntry> Load(string path)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > MaxBytes)
                return [];
            var saved = JsonSerializer.Deserialize<List<MatchEntry?>>(File.ReadAllText(path), Json);
            return saved is null ? [] : [.. saved.OfType<MatchEntry>().Where(m => !string.IsNullOrWhiteSpace(m.Map) && Enum.IsDefined(m.Result)).Take(Max)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }
}
