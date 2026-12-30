using System.Globalization;
using Masthead.Core.Content;

namespace Masthead.Cs2;

/// <summary>Maçın ada sayfası, satırları ve bildirimleri. <c>isOn</c> kullanıcının ayarlarıdır.</summary>
public static class Cs2View
{
    public const string ContentId = "cs2", OverlayId = "match";

    public static readonly IslandIcon Icon = new("\uE7FC");

    public static readonly IReadOnlyList<string> Settings =
    [
        "notice-kill", "notice-multikill", "notice-assist", "notice-death", "notice-mvp", "notice-low-health", "notice-bomb",
        "notice-round", "notice-halftime", "notice-match",
        "bomb", "bomb-countdown", "score", "loss-streak", "round", "map",
        "health", "money", "weapon", "grenades", "kda", "round-stats", "waiting", "overlay", "overlay-in-game",
        "history", "history-streak", "history-notice",
    ];

    public static IslandOverlay Overlay(Cs2Snapshot view, Func<string, bool> isOn) =>
        new(OverlayId, Rows(view, isOn)) { Title = Texts.Get("game.short"), OnlyInGame = isOn("overlay-in-game") };

    public static IslandContent Match(Cs2Snapshot view, Func<string, bool> isOn)
    {
        string? score = isOn("score") ? Score(view) : null, round = RoundText(view, isOn);
        var rows = Rows(view, isOn);
        return new IslandContent(ContentId, isOn("map") && view.State.Map is { } map ? MapName(map) : Texts.Get("game.name"),
            Text: score is null ? round : round is null ? score : $"{score} · {round}",
            Icon: Icon,
            Progress: isOn("bomb") && isOn("bomb-countdown") && view.BombLeft is { } left ? left / Cs2Tracker.BombTime : null,
            Rows: rows.Count > 0 ? rows : null);
    }

    public static IReadOnlyList<IslandRow> Rows(Cs2Snapshot view, Func<string, bool> isOn)
    {
        var rows = new List<IslandRow>();
        var state = view.State;
        var own = view.Own;
        void Add(string setting, string label, string? text, string? note = null)
        {
            if (text is not null && isOn(setting))
                rows.Add(new IslandRow(setting, label, text, Note: note));
        }

        int? streak = view.Team switch { "CT" => state.LossStreakCT, "T" => state.LossStreakT, _ => null };
        Add("score", Texts.Get("row.score"), Score(view),
            streak > 0 && isOn("loss-streak") ? Texts.Format("score.streak", ("count", Number(streak.Value))) : null);
        if (RoundText(view, isOn) is { } round)
            rows.Add(new IslandRow("round", Texts.Get("row.round"), round));
        if (own is null)
            return rows;

        Add("health", Texts.Get("row.health"), view.Dead ? Texts.Get("health.dead") : Health(own));
        Add("money", Texts.Get("row.money"), Money(own));
        if (!view.Dead)
        {
            if (Gun(own) is { } gun)
                Add("weapon", WeaponName(gun.Name), gun.Reserve is { } reserve
                    ? $"{Number(gun.Clip!.Value)}/{Number(gun.ClipMax!.Value)} · {Number(reserve)}"
                    : $"{Number(gun.Clip!.Value)}/{Number(gun.ClipMax!.Value)}");
            Add("grenades", Texts.Get("row.grenades"), Grenades(own));
        }
        if (own is { Kills: { } kills, Deaths: { } deaths, Assists: { } assists })
            Add("kda", Texts.Get("row.kda"), $"{Number(kills)} / {Number(deaths)} / {Number(assists)}",
                Texts.Format("kda.ratio", ("ratio", ((double)kills / Math.Max(1, deaths)).ToString("0.00", CultureInfo.InvariantCulture))));
        if (own.RoundKills is { } now)
        {
            string text = Texts.Count("round.kills", now);
            if (own.RoundHeadshots > 0)
                text += $" ({Texts.Format("round.headshots", ("count", Number(own.RoundHeadshots.Value)))})";
            if (own.RoundDamage is { } damage)
                text += $" · {Texts.Format("round.damage", ("count", Number(damage)))}";
            Add("round-stats", Texts.Get("row.roundStats"), text);
        }
        return rows;
    }

    /// <summary>Seri öldürme bildirimi açıksa aynı öldürmenin tek bildirimi ayrıca çıkmaz.</summary>
    public static IReadOnlyList<IslandContent> Notices(IReadOnlyList<Cs2Event> events, Func<string, bool> isOn)
    {
        bool multi = events.Any(e => e.Kind == Cs2EventKind.MultiKill) && isOn("notice-multikill");
        var notices = new List<IslandContent>();
        foreach (var e in events)
        {
            (string setting, string title, string? text) = e.Kind switch
            {
                Cs2EventKind.Kill => ("notice-kill", Texts.Get("notice.kill"), e.Headshot ? Texts.Get("notice.headshot") : null),
                Cs2EventKind.MultiKill => ("notice-multikill", e.Count switch
                {
                    3 => Texts.Get("notice.triple"),
                    4 => Texts.Get("notice.quad"),
                    _ => Texts.Get("notice.ace"),
                }, null),
                Cs2EventKind.Assist => ("notice-assist", Texts.Get("notice.assist"), null),
                Cs2EventKind.Death => ("notice-death", Texts.Get("notice.death"), null),
                Cs2EventKind.Mvp => ("notice-mvp", Texts.Get("notice.mvp"), null),
                Cs2EventKind.LowHealth => ("notice-low-health", Texts.Get("notice.lowHealth"), $"{Number(e.Count)} HP"),
                Cs2EventKind.BombPlanted => ("notice-bomb", Texts.Get("bomb.planted"), null),
                Cs2EventKind.BombDefused => ("notice-bomb", Texts.Get("bomb.defused"), null),
                Cs2EventKind.BombExploded => ("notice-bomb", Texts.Get("bomb.exploded"), null),
                Cs2EventKind.RoundWon => ("notice-round", Texts.Get("notice.roundWon"), null),
                Cs2EventKind.RoundLost => ("notice-round", Texts.Get("notice.roundLost"), null),
                Cs2EventKind.MatchWon => ("notice-match", Texts.Get("notice.matchWon"), null),
                Cs2EventKind.MatchLost => ("notice-match", Texts.Get("notice.matchLost"), null),
                Cs2EventKind.MatchDraw => ("notice-match", Texts.Get("notice.matchDraw"), null),
                _ => ("notice-halftime", Texts.Get("notice.halftime"), (string?)null),
            };
            if (isOn(setting) && !(multi && e.Kind == Cs2EventKind.Kill))
                notices.Add(new IslandContent($"cs2-{setting}", title, text, Icon));
        }
        return notices;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Kullanıcının takımı önde; izleyiciyken CT solda.</summary>
    private static string? Score(Cs2Snapshot view)
    {
        if (view.State is not { ScoreCT: { } ct, ScoreT: { } t })
            return null;
        return view.Team switch
        {
            "CT" => $"{Number(ct)} : {Number(t)} (CT)",
            "T" => $"{Number(t)} : {Number(ct)} (T)",
            _ => $"CT {Number(ct)} : {Number(t)} T",
        };
    }

    private static string? RoundText(Cs2Snapshot view, Func<string, bool> isOn)
    {
        var state = view.State;
        if (isOn("bomb") && state.Bomb is "planted" or "defused" or "exploded")
        {
            if (state.Bomb == "defused")
                return Texts.Get("bomb.defused");
            if (state.Bomb == "exploded")
                return Texts.Get("bomb.exploded");
            return view.BombLeft is { } left && isOn("bomb-countdown")
                ? Texts.Format("bomb.countdown", ("seconds", Number((int)Math.Ceiling(left.TotalSeconds))))
                : Texts.Get("bomb.planted");
        }
        if (!isOn("round"))
            return null;
        if (state.MapPhase == "warmup")
            return Texts.Get("round.warmup");
        if (state.MapPhase == "intermission")
            return Texts.Get("notice.halftime");
        if (state.MapPhase == "gameover")
            return Texts.Get("round.gameover");
        if (state.Round is not { } done)
            return null;
        // Raund bitince sayaç hemen artar.
        string number = Number(state.RoundPhase == "over" ? Math.Max(1, done) : done + 1);
        return state.RoundPhase switch
        {
            "freezetime" => Texts.Format("round.buy", ("number", number)),
            "over" => Texts.Format("round.over", ("number", number)),
            _ => Texts.Format("round.number", ("number", number)),
        };
    }

    private static string? Health(GsiState own)
    {
        if (own.Health is not { } health)
            return null;
        string text = $"{Number(health)} HP";
        if (own.Armor is { } armor)
        {
            text += $" · {Texts.Format("health.armor", ("count", Number(armor)))}";
            if (own.Helmet)
                text += $" + {Texts.Get("health.helmet")}";
        }
        return text;
    }

    private static string? Money(GsiState own)
    {
        if (own.Money is not { } money)
            return null;
        string text = $"${Number(money)}";
        if (own.EquipValue is { } gear)
            text += $" · {Texts.Format("money.gear", ("value", $"${Number(gear)}"))}";
        if (own.DefuseKit)
            text += $" · {Texts.Get("money.kit")}";
        return text;
    }

    /// <summary>Eldeki silah; elde bıçak veya bomba varsa ana silah.</summary>
    private static GsiWeapon? Gun(GsiState own)
    {
        var guns = own.Weapons.Where(w => w is { Clip: not null, ClipMax: not null }).ToArray();
        return guns.FirstOrDefault(w => w.State is "active" or "reloading")
            ?? guns.FirstOrDefault(w => w.Type != "Pistol") ?? guns.FirstOrDefault();
    }

    private static string? Grenades(GsiState own)
    {
        var names = own.Weapons.Where(w => w.Type == "Grenade").Select(w =>
        {
            string key = Short(w.Name);
            string name = key is "flashbang" or "smokegrenade" or "hegrenade" or "molotov" or "incgrenade" or "decoy"
                ? Texts.Get($"nade.{key}") : key;
            return w.Reserve > 1 ? $"{name} x{Number(w.Reserve.Value)}" : name;
        }).ToArray();
        return names.Length > 0 ? string.Join(", ", names) : null;
    }

    private static string Short(string weapon) => weapon.StartsWith("weapon_", StringComparison.Ordinal) ? weapon[7..] : weapon;

    private static string WeaponName(string weapon) => Short(weapon) switch
    {
        "ak47" => "AK-47", "m4a1" => "M4A4", "m4a1_silencer" => "M4A1-S", "awp" => "AWP", "deagle" => "Desert Eagle",
        "revolver" => "R8 Revolver", "glock" => "Glock-18", "hkp2000" => "P2000", "usp_silencer" => "USP-S", "p250" => "P250",
        "tec9" => "Tec-9", "fiveseven" => "Five-SeveN", "cz75a" => "CZ75-Auto", "elite" => "Dual Berettas", "mac10" => "MAC-10",
        "mp9" => "MP9", "mp7" => "MP7", "mp5sd" => "MP5-SD", "ump45" => "UMP-45", "p90" => "P90", "bizon" => "PP-Bizon",
        "nova" => "Nova", "xm1014" => "XM1014", "sawedoff" => "Sawed-Off", "mag7" => "MAG-7", "m249" => "M249", "negev" => "Negev",
        "galilar" => "Galil AR", "famas" => "FAMAS", "aug" => "AUG", "sg556" => "SG 553", "ssg08" => "SSG 08",
        "scar20" => "SCAR-20", "g3sg1" => "G3SG1", "taser" => "Zeus x27",
        var other => other.ToUpperInvariant(),
    };

    /// <summary><c>de_dust2</c> yerine <c>Dust2</c>; atölye haritalarında yol atılır.</summary>
    internal static string MapName(string map)
    {
        string name = map[(map.LastIndexOf('/') + 1)..];
        if (name.Length > 3 && name[2] == '_')
            name = name[3..];
        return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name[1..].Replace('_', ' ') : map;
    }
}
