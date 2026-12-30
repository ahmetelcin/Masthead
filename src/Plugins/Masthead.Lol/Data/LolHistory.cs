using System.Text.Json;
using System.Text.Json.Serialization;

namespace Masthead.Lol;

[JsonConverter(typeof(JsonStringEnumConverter<LolResult>))]
public enum LolResult
{
    Unknown, Win, Loss,
}

/// <summary>Biten maç; yalnızca kullanıcının kendi bilgileri.</summary>
/// <param name="Seconds">Maçın süresi.</param>
public sealed record LolMatch(string Champion, string Mode, LolResult Result, int Kills, int Deaths, int Assists, int CreepScore, int Seconds,
    DateTimeOffset Date);

/// <summary>Son maçlar, en yenisi başta.</summary>
public sealed class LolHistory(string folder)
{
    public const int Max = 20;
    private const int MaxBytes = 256 * 1024;

    private readonly string _file = Path.Combine(folder, "matches.json");
    private IReadOnlyList<LolMatch>? _matches;

    public IReadOnlyList<LolMatch> Matches => _matches ??= Read();

    /// <returns>Diske yazılamadıysa <c>false</c>; maç yine de listede kalır.</returns>
    public bool Add(LolMatch match)
    {
        _matches = [match, .. Matches.Take(Max - 1)];
        try
        {
            Directory.CreateDirectory(folder);
            // Yarım kalan yazma eski dosyayı bozmasın.
            string temporary = _file + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_matches));
            File.Move(temporary, _file, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private IReadOnlyList<LolMatch> Read()
    {
        try
        {
            var file = new FileInfo(_file);
            if (!file.Exists || file.Length > MaxBytes)
                return [];
            var read = JsonSerializer.Deserialize<LolMatch?[]>(File.ReadAllText(_file));
            return read is null ? [] : [.. read.OfType<LolMatch>().Where(m => m.Champion is not null && m.Mode is not null).Take(Max)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    public static (int Wins, int Losses) Totals(IReadOnlyList<LolMatch> matches) =>
        (matches.Count(m => m.Result == LolResult.Win), matches.Count(m => m.Result == LolResult.Loss));

    /// <summary>En yeni maçtan geriye aynı sonucun sayısı; sonucu bilinmeyenler sayılmaz ve seriyi bozmaz.</summary>
    public static (LolResult Result, int Count) Streak(IReadOnlyList<LolMatch> matches)
    {
        var known = matches.Where(m => m.Result is LolResult.Win or LolResult.Loss).ToArray();
        return known.Length == 0 ? (LolResult.Unknown, 0) : (known[0].Result, known.TakeWhile(m => m.Result == known[0].Result).Count());
    }
}
