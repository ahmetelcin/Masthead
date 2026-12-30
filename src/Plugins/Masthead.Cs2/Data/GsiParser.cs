using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Masthead.Cs2;

public sealed record GsiWeapon(string Name, string? Type, string? State, int? Clip, int? ClipMax, int? Reserve);

/// <summary>Bir GSI iletisinin kullanılan kısmı. Oyun göndermediyse alan boştur.</summary>
public sealed record GsiState
{
    public string? ProviderId { get; init; }
    public string? Map { get; init; }
    public string? MapPhase { get; init; }
    public string? Mode { get; init; }
    /// <summary>map.round: biten raund sayısı.</summary>
    public int? Round { get; init; }
    public int? ScoreCT { get; init; }
    public int? ScoreT { get; init; }
    public int? LossStreakCT { get; init; }
    public int? LossStreakT { get; init; }
    public string? RoundPhase { get; init; }
    public string? WinTeam { get; init; }
    /// <summary>round.bomb: planted, defused, exploded.</summary>
    public string? Bomb { get; init; }
    /// <summary>Oyuncu bloğu; izlerken başka birinindir.</summary>
    public string? PlayerId { get; init; }
    public string? Team { get; init; }
    public int? Health { get; init; }
    public int? Armor { get; init; }
    public bool Helmet { get; init; }
    public bool DefuseKit { get; init; }
    public int? Money { get; init; }
    public int? EquipValue { get; init; }
    public int? RoundKills { get; init; }
    public int? RoundHeadshots { get; init; }
    public int? RoundDamage { get; init; }
    public int? Kills { get; init; }
    public int? Assists { get; init; }
    public int? Deaths { get; init; }
    public int? Mvps { get; init; }
    public int? Score { get; init; }
    public IReadOnlyList<GsiWeapon> Weapons { get; init; } = [];

    public bool Spectating => PlayerId is not null && ProviderId is not null && PlayerId != ProviderId;

    /// <summary>Oyuncu bloğu kesin olarak kullanıcının.</summary>
    public bool Own => PlayerId is not null && PlayerId == ProviderId;
}

public enum GsiError { None, Invalid, Token, Game }

public static class GsiParser
{
    private const int MaxName = 64, MaxWeapons = 16, AppId = 730;

    /// <summary>Anahtarı sabit sürede karşılaştırır; tutmayan iletinin gerisine bakılmaz.</summary>
    public static GsiError Parse(string json, string token, out GsiState? state)
    {
        state = null;
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        }
        catch (JsonException)
        {
            return GsiError.Invalid;
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return GsiError.Invalid;
            try
            {
                return Read(root, token, out state);
            }
            catch (InvalidOperationException)
            {
                // Metindeki yarım karakter çifti okunurken çıkar.
                return GsiError.Invalid;
            }
        }
    }

    private static GsiError Read(JsonElement root, string token, out GsiState? state)
    {
        state = null;
        if (Str(Obj(root, "auth"), "token", int.MaxValue) is not { } sent || !Same(sent, token))
            return GsiError.Token;
        var provider = Obj(root, "provider");
        if (Int(provider, "appid") is { } app && app != AppId)
            return GsiError.Game;

        var map = Obj(root, "map");
        var round = Obj(root, "round");
        var player = Obj(root, "player");
        var own = Obj(player, "state");
        var stats = Obj(player, "match_stats");
        var ct = Obj(map, "team_ct");
        var t = Obj(map, "team_t");
        state = new GsiState
        {
            ProviderId = Str(provider, "steamid"),
            Map = Str(map, "name"),
            MapPhase = Str(map, "phase"),
            Mode = Str(map, "mode"),
            Round = Int(map, "round"),
            ScoreCT = Int(ct, "score"),
            ScoreT = Int(t, "score"),
            LossStreakCT = Int(ct, "consecutive_round_losses"),
            LossStreakT = Int(t, "consecutive_round_losses"),
            RoundPhase = Str(round, "phase"),
            WinTeam = Str(round, "win_team"),
            Bomb = Str(round, "bomb"),
            PlayerId = Str(player, "steamid"),
            Team = Str(player, "team"),
            Health = Int(own, "health"),
            Armor = Int(own, "armor"),
            Helmet = Flag(own, "helmet"),
            DefuseKit = Flag(own, "defusekit"),
            Money = Int(own, "money"),
            EquipValue = Int(own, "equip_value"),
            RoundKills = Int(own, "round_kills"),
            RoundHeadshots = Int(own, "round_killhs"),
            RoundDamage = Int(own, "round_totaldmg"),
            Kills = Int(stats, "kills"),
            Assists = Int(stats, "assists"),
            Deaths = Int(stats, "deaths"),
            Mvps = Int(stats, "mvps"),
            Score = Int(stats, "score"),
            Weapons = Weapons(Obj(player, "weapons")),
        };
        return GsiError.None;
    }

    private static GsiWeapon[] Weapons(JsonElement? weapons) => weapons is not { } all ? [] :
    [
        .. all.EnumerateObject().Where(w => w.Value.ValueKind == JsonValueKind.Object && Str(w.Value, "name") is not null).Take(MaxWeapons)
            .Select(w => new GsiWeapon(Str(w.Value, "name")!, Str(w.Value, "type"), Str(w.Value, "state"),
                Int(w.Value, "ammo_clip"), Int(w.Value, "ammo_clip_max"), Int(w.Value, "ammo_reserve"))),
    ];

    private static bool Same(string sent, string token) => CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(Encoding.UTF8.GetBytes(sent)), SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static JsonElement? Obj(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    private static int? Int(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            && v.TryGetInt32(out int number) && number >= 0 ? number : null;

    private static bool Flag(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static string? Str(JsonElement? parent, string name, int max = MaxName) =>
        parent is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            && v.GetString() is { Length: > 0 } text ? (text.Length > max ? text[..max] : text) : null;
}
