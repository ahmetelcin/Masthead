using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Lol;

/// <summary>Maç sayfası, geçmiş sayfası ve bildirimler. <c>isOn</c> kullanıcının ayarlarıdır.</summary>
public static class LolView
{
    public const string ContentId = "main", HistoryId = "history", OverlayId = "match";

    public static readonly IslandIcon Icon = new("\uE7FC");

    public static readonly IReadOnlyList<string> Settings =
    [
        "notice-kill", "notice-double", "notice-multikill", "notice-death", "notice-assist", "notice-first-blood",
        "notice-dragon", "notice-baron", "notice-tower", "notice-match",
        "score", "time", "mode", "dragons", "barons", "heralds", "towers",
        "kda", "cs", "cs-per-min", "gold", "level", "ward", "health", "respawn",
        "overlay", "overlay-in-game", "history", "waiting",
    ];

    public static IslandContent Match(LolSnapshot view, Func<string, bool> isOn)
    {
        var rows = Rows(view, isOn);
        var parts = new[] { isOn("time") ? Clock(view.Data.Time) : null, Result(view.Won) }.OfType<string>().ToArray();
        return new IslandContent(ContentId, (isOn("mode") ? ModeName(view.Data.Mode) : null) ?? Texts.Get("game.name"),
            parts.Length > 0 ? string.Join(" · ", parts) : null, Icon, Rows: rows.Count > 0 ? rows : null, PanelOnly: true);
    }

    public static IslandContent Waiting() => new(ContentId, Texts.Get("game.name"), Texts.Get("page.waiting"), Icon, PanelOnly: true);

    public static IslandOverlay Overlay(LolSnapshot view, Func<string, bool> isOn) => new(OverlayId, Rows(view, isOn))
    {
        Title = isOn("time") ? $"{Texts.Get("game.short")} · {Clock(view.Data.Time)}" : Texts.Get("game.short"),
        OnlyInGame = isOn("overlay-in-game"),
    };

    public static IReadOnlyList<IslandRow> Rows(LolSnapshot view, Func<string, bool> isOn)
    {
        var rows = new List<IslandRow>();
        var data = view.Data;
        bool tft = data.Mode == "TFT", arena = data.Mode == "CHERRY", teams = LolTracker.HasTeams(data.Mode);
        bool rift = teams && data.Map == 11;
        void Add(string id, string label, IEnumerable<string?> parts, string? note = null)
        {
            var shown = parts.OfType<string>().ToArray();
            if (shown.Length > 0)
                rows.Add(new IslandRow(id, label, string.Join(" · ", shown), Note: note));
        }

        if (isOn("score") && view.Score is { } score)
            Add("score", Texts.Get("row.score"), [Versus(score)]);
        if (view.Me is not { } me || data.Self is not { } self)
            return rows;

        if (!tft && isOn("kda"))
            Add("kda", Texts.Get("row.kda"), [$"{Number(me.Kills)} / {Number(me.Deaths)} / {Number(me.Assists)}"],
                Texts.Format("kda.ratio", ("ratio", ((me.Kills + me.Assists) / (double)Math.Max(1, me.Deaths)).ToString("0.00", CultureInfo.InvariantCulture))));
        if (!tft && !arena && me.CreepScore is { } cs)
            Add("cs", Texts.Get("row.cs"),
            [
                isOn("cs") ? Number(cs) : null,
                // İlk dakikada oran anlamsız büyür.
                isOn("cs-per-min") && data.Time >= 60 ? Texts.Format("cs.perMinute", ("value", (cs / (data.Time / 60)).ToString("0.0", CultureInfo.InvariantCulture))) : null,
            ]);
        Add("gold", Texts.Get("row.gold"),
        [
            !tft && isOn("gold") && self.Gold is { } gold ? Texts.Format("gold.value", ("count", Number((int)Math.Max(0, gold)))) : null,
            isOn("level") && (self.Level ?? me.Level) is { } level ? Texts.Format("level.value", ("number", Number(level))) : null,
        ]);
        if (!tft)
        {
            if (me.Dead)
            {
                if (isOn("respawn") && me.Respawn > 0)
                    Add("health", Texts.Get("row.health"), [Texts.Format("health.respawn", ("seconds", Number((int)Math.Ceiling(me.Respawn))))]);
                else if (isOn("health"))
                    Add("health", Texts.Get("row.health"), [Texts.Get("health.dead")]);
            }
            else if (isOn("health") && self is { Health: { } health, MaxHealth: > 0 and var max })
                Add("health", Texts.Get("row.health"), [$"{Number((int)Math.Ceiling(health))} / {Number((int)Math.Ceiling(max))}"]);
        }
        if (rift && isOn("ward") && me.WardScore is { } ward)
            Add("ward", Texts.Get("row.ward"), [ward.ToString("0", CultureInfo.InvariantCulture)]);
        if (rift && view.Score is not null)
        {
            Add("objectives", Texts.Get("row.objectives"),
            [
                isOn("dragons") ? Texts.Format("objective.dragon", ("value", Pair(view.Dragons))) : null,
                isOn("barons") ? Texts.Format("objective.baron", ("value", Pair(view.Barons))) : null,
                isOn("heralds") ? Texts.Format("objective.herald", ("value", Pair(view.Heralds))) : null,
            ]);
        }
        // Başka haritalarda kule ancak yıkıldıysa gösterilir.
        if (teams && view.Score is not null && isOn("towers") && (data.Map is 11 or 12 || view.Towers != default))
            Add("towers", Texts.Get("row.towers"), [Versus(view.Towers)]);
        return rows;
    }

    /// <summary>Seri öldürme bildirimi çıkıyorsa aynı öldürme ayrıca bildirilmez.</summary>
    public static IReadOnlyList<IslandContent> Notices(IReadOnlyList<LolNotice> events, Func<string, bool> isOn)
    {
        bool multi = events.Any(e => e.Kind == LolEventKind.MultiKill && isOn(MultiSetting(e.Count)));
        var notices = new List<IslandContent>();
        foreach (var e in events)
        {
            string? side = e.Ours switch { true => Texts.Get("notice.ours"), false => Texts.Get("notice.theirs"), _ => null };
            (string setting, string title, string? text) = e.Kind switch
            {
                LolEventKind.Kill => ("notice-kill", Texts.Get("notice.kill"), null),
                LolEventKind.MultiKill => (MultiSetting(e.Count), e.Count switch
                {
                    2 => Texts.Get("notice.double"),
                    3 => Texts.Get("notice.triple"),
                    4 => Texts.Get("notice.quadra"),
                    _ => Texts.Get("notice.penta"),
                }, null),
                LolEventKind.Death => ("notice-death", Texts.Get("notice.death"), null),
                LolEventKind.Assist => ("notice-assist", Texts.Get("notice.assist"), null),
                LolEventKind.FirstBlood => ("notice-first-blood", Texts.Get("notice.firstBlood"), null),
                LolEventKind.Dragon => ("notice-dragon", Texts.Get("notice.dragon"), side),
                LolEventKind.Baron => ("notice-baron", Texts.Get("notice.baron"), side),
                LolEventKind.Tower => ("notice-tower", Texts.Get("notice.tower"), side),
                LolEventKind.Inhibitor => ("notice-tower", Texts.Get("notice.inhibitor"), side),
                LolEventKind.MatchWon => ("notice-match", Texts.Get("result.won"), null),
                _ => ("notice-match", Texts.Get("result.lost"), (string?)null),
            };
            if (isOn(setting) && !(multi && e.Kind == LolEventKind.Kill))
                notices.Add(new IslandContent($"lol-{setting}", title, text, Icon));
        }
        return notices;
    }

    /// <returns>Kayıtlı maç yoksa <c>null</c>.</returns>
    public static IslandContent? History(IReadOnlyList<LolMatch> matches)
    {
        if (matches.Count == 0)
            return null;
        var (wins, losses) = LolHistory.Totals(matches);
        string text = Texts.Format("history.totals", ("wins", Number(wins)), ("losses", Number(losses)));
        var (result, count) = LolHistory.Streak(matches);
        if (count > 1)
            text += " · " + (result == LolResult.Win
                ? Texts.Format("history.winStreak", ("count", Number(count)))
                : Texts.Format("history.lossStreak", ("count", Number(count))));
        var rows = matches.Take(ContentRules.MaxRows).Select((m, i) =>
        {
            string outcome = m.Result switch
            {
                LolResult.Win => Texts.Get("history.win"),
                LolResult.Loss => Texts.Get("history.loss"),
                _ => Texts.Get("history.unknown"),
            };
            string date = m.Date.ToString("d MMM", Language.Culture);
            return new IslandRow($"match-{Number(i)}", m.Champion,
                $"{outcome} · {Number(m.Kills)}/{Number(m.Deaths)}/{Number(m.Assists)} · {Number(m.CreepScore)} CS · {Clock(m.Seconds)}",
                Note: ModeName(m.Mode) is { } mode ? $"{date} · {mode}" : date);
        }).ToArray();
        return new IslandContent(HistoryId, Texts.Get("history.title"), text, Icon, Rows: rows, PanelOnly: true);
    }

    /// <returns>Bilinmeyen kipte <c>null</c>.</returns>
    public static string? ModeName(string mode) => mode switch
    {
        "CLASSIC" => Texts.Get("mode.classic"),
        "ARAM" or "KIWI" => Texts.Get("mode.aram"),
        "CHERRY" => Texts.Get("mode.arena"),
        "TFT" => Texts.Get("mode.tft"),
        "URF" or "ARURF" => Texts.Get("mode.urf"),
        "ONEFORALL" => Texts.Get("mode.oneForAll"),
        "NEXUSBLITZ" => Texts.Get("mode.blitz"),
        "ULTBOOK" => Texts.Get("mode.spellbook"),
        "STRAWBERRY" => Texts.Get("mode.swarm"),
        "PRACTICETOOL" => Texts.Get("mode.practice"),
        "TUTORIAL" => Texts.Get("mode.tutorial"),
        _ => null,
    };

    private static string MultiSetting(int count) => count >= 3 ? "notice-multikill" : "notice-double";

    private static string? Result(bool? won) => won switch { true => Texts.Get("result.won"), false => Texts.Get("result.lost"), _ => null };

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Versus(LolPair pair) => $"{Number(pair.Own)} : {Number(pair.Enemy)}";

    private static string Pair(LolPair pair) => $"{Number(pair.Own)}-{Number(pair.Enemy)}";

    private static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Floor(seconds));
        return time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
    }
}
