using System.Text.Json;

namespace Masthead.Lol;

/// <param name="Names">Olaylarda bu oyuncu için geçebilecek adlar; yalnızca eşleştirmek içindir, gösterilmez.</param>
public sealed record LolPlayer(IReadOnlyList<string> Names, string? RiotId, string? SummonerName, string? Team, string? Champion,
    bool Dead, double Respawn, int? Level, int Kills, int Deaths, int Assists, int? CreepScore, double? WardScore);

/// <summary>Kullanıcının kendisi; izleyiciyken yoktur.</summary>
public sealed record LolSelf(string? RiotId, string? SummonerName, double? Gold, int? Level, double? Health, double? MaxHealth);

public sealed record LolEvent(int Id, string Name, double Time, string? Killer, string? Victim, IReadOnlyList<string> Assisters,
    string? Recipient, int Streak, string? Target, string? Result);

public sealed record LolData(string Mode, int? Map, double Time, LolSelf? Self, IReadOnlyList<LolPlayer> Players, IReadOnlyList<LolEvent> Events);

/// <summary><c>allgamedata</c> yanıtı. Eksik veya türü yanlış alanlar atlanır.</summary>
public static class LolParser
{
    private const int MaxPlayers = 40, MaxEvents = 5000;

    /// <returns>Maç verisi değilse <c>null</c>.</returns>
    public static LolData? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (Child(root, "gameData") is not { } game || Number(game, "gameTime") is not { } time || time < 0)
                return null;
            var events = Child(root, "events") is { } list ? Items(list, "Events", MaxEvents) : [];
            return new LolData(
                Text(game, "gameMode") ?? "",
                Whole(game, "mapNumber"),
                time,
                Child(root, "activePlayer") is { } active ? Self(active) : null,
                [.. Items(root, "allPlayers", MaxPlayers).Select(Player)],
                [.. events.Select(Event).OfType<LolEvent>()]);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static LolSelf? Self(JsonElement active)
    {
        string? id = Text(active, "riotId"), name = Text(active, "summonerName");
        if (id is null && name is null)
            return null;
        var stats = Child(active, "championStats");
        return new LolSelf(id, name, Number(active, "currentGold"), Whole(active, "level"),
            stats is { } s ? Number(s, "currentHealth") : null, stats is { } m ? Number(m, "maxHealth") : null);
    }

    private static LolPlayer Player(JsonElement p)
    {
        string? id = Text(p, "riotId"), name = Text(p, "summonerName"), game = Text(p, "riotIdGameName");
        var scores = Child(p, "scores");
        int Score(string key) => scores is { } s ? Whole(s, key) ?? 0 : 0;
        return new LolPlayer(
            [.. new[] { id, name, game, Short(id), Short(name) }.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)],
            id, name, Text(p, "team"), Text(p, "championName"),
            Flag(p, "isDead"), Number(p, "respawnTimer") ?? 0, Whole(p, "level"),
            Score("kills"), Score("deaths"), Score("assists"),
            scores is { } c ? Whole(c, "creepScore") : null,
            scores is { } w ? Number(w, "wardScore") : null);
    }

    private static LolEvent? Event(JsonElement e)
    {
        if (Whole(e, "EventID") is not { } id || Text(e, "EventName") is not { } name)
            return null;
        var assisters = e.TryGetProperty("Assisters", out var a) && a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Take(MaxPlayers).Select(v => v.GetString()!).ToArray()
            : [];
        return new LolEvent(id, name, Number(e, "EventTime") ?? 0, Text(e, "KillerName"), Text(e, "VictimName"), assisters,
            Text(e, "Recipient"), Whole(e, "KillStreak") ?? 0, Text(e, "TurretKilled") ?? Text(e, "InhibKilled"), Text(e, "Result"));
    }

    /// <summary><c>Ad#ETIKET</c> yerine <c>Ad</c>.</summary>
    private static string? Short(string? name) => name?.IndexOf('#', StringComparison.Ordinal) is > 0 and var at ? name[..at] : null;

    private static JsonElement? Child(JsonElement parent, string key) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    private static IEnumerable<JsonElement> Items(JsonElement parent, string key, int max) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object).Take(max)
            : [];

    private static string? Text(JsonElement parent, string key) =>
        parent.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 and <= 100 } text ? text : null;

    private static double? Number(JsonElement parent, string key) =>
        parent.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double n) && double.IsFinite(n) && Math.Abs(n) < 1e7 ? n : null;

    private static int? Whole(JsonElement parent, string key) => Number(parent, key) is { } n ? (int)n : null;

    private static bool Flag(JsonElement parent, string key) => parent.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
}
