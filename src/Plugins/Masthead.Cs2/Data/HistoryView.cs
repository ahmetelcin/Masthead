using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Cs2;

/// <summary>Maç geçmişi sayfası, seçili maçın ayrıntısı ve seri bildirimi.</summary>
public static class HistoryView
{
    public const string PageId = "history", DetailId = "history-match", ClearAction = "clear";

    public static readonly IslandIcon Icon = new("\uE81C");

    public static string RowId(MatchEntry match) => $"m{match.At.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)}";

    public static IslandContent Page(IReadOnlyList<MatchEntry> matches, DateTimeOffset now, bool streak, bool confirming) =>
        new(PageId, Texts.Get("history.title"), Summary(matches, streak), Icon,
            Actions: [new IslandAction(ClearAction, confirming ? Texts.Get("history.clearConfirm") : Texts.Get("history.clear"), Selected: confirming)],
            PanelOnly: true,
            Rows: [.. matches.Take(ContentRules.MaxRows).Select(m => new IslandRow(RowId(m), Cs2View.MapName(m.Map), Result(m),
                Note: $"{Sign(m.Result)} · {Number(m.Kills)}/{Number(m.Deaths)}/{Number(m.Assists)} · {Phrases.Ago(now - m.At)}",
                Action: RowId(m), Peek: RowId(m)))],
            Layout: IslandLayout.Inbox);

    /// <summary>Büyük menüde listenin yanında durur; dar başlığa sığmayan özet burada tam okunur.</summary>
    public static IslandContent Detail(IReadOnlyList<MatchEntry> matches, MatchEntry match, DateTimeOffset now, bool streak)
    {
        var lines = new List<string> { $"{Texts.Get("row.kda")}: {Number(match.Kills)} / {Number(match.Deaths)} / {Number(match.Assists)}" };
        lines.Add($"{Texts.Get("history.mvps")}: {Number(match.Mvps)}");
        if (match.Score is { } score)
            lines.Add($"{Texts.Get("history.points")}: {Number(score)}");
        if (match.Seconds is { } seconds)
            lines.Add($"{Texts.Get("history.duration")}: {Phrases.Minutes(Math.Max(1, seconds / 60))}");
        lines.Add("");
        lines.Add(Summary(matches, streak));
        string text = $"{ResultName(match.Result)} · {Phrases.Ago(now - match.At)}";
        if (Mode(match.Mode) is { } mode)
            text = $"{mode} · {text}";
        return new IslandContent(DetailId, $"{Cs2View.MapName(match.Map)} · {Result(match)}", text, Icon, Layout: IslandLayout.Detail)
        {
            LongText = string.Join('\n', lines),
            CompanionOf = new ContentKey("cs2", PageId),
            OfRow = RowId(match),
        };
    }

    /// <returns>Seri ikiden kısaysa <c>null</c>.</returns>
    public static IslandContent? Notice(IReadOnlyList<MatchEntry> matches)
    {
        var (result, count) = MatchStore.Streak(matches);
        return count < 2 ? null : new IslandContent("cs2-history-notice", StreakText(result, count), Icon: Icon);
    }

    private static string Summary(IReadOnlyList<MatchEntry> matches, bool streak)
    {
        string text = Texts.Format("history.totals",
            ("wins", Number(matches.Count(m => m.Result == MatchResult.Win))), ("losses", Number(matches.Count(m => m.Result == MatchResult.Loss))));
        if (streak && MatchStore.Streak(matches) is { Count: > 0 } run)
            text += $" · {StreakText(run.Result, run.Count)}";
        double ratio = (double)matches.Sum(m => (long)m.Kills) / Math.Max(1, matches.Sum(m => (long)m.Deaths));
        return $"{text} · {Texts.Format("kda.ratio", ("ratio", ratio.ToString("0.00", CultureInfo.InvariantCulture)))}";
    }

    private static string StreakText(MatchResult result, int count) =>
        result == MatchResult.Win ? Texts.Count("history.streak.wins", count) : Texts.Count("history.streak.losses", count);

    private static string Result(MatchEntry match) => $"{Number(match.Own)} : {Number(match.Enemy)}";

    private static string Sign(MatchResult result) => result switch
    {
        MatchResult.Win => Texts.Get("history.sign.win"),
        MatchResult.Loss => Texts.Get("history.sign.loss"),
        MatchResult.Draw => Texts.Get("history.sign.draw"),
        _ => Texts.Get("history.sign.left"),
    };

    private static string ResultName(MatchResult result) => result switch
    {
        MatchResult.Win => Texts.Get("notice.matchWon"),
        MatchResult.Loss => Texts.Get("notice.matchLost"),
        MatchResult.Draw => Texts.Get("notice.matchDraw"),
        _ => Texts.Get("history.left"),
    };

    private static string? Mode(string? mode) => mode switch
    {
        "competitive" => Texts.Get("mode.competitive"),
        "casual" => Texts.Get("mode.casual"),
        "scrimcomp2v2" => Texts.Get("mode.wingman"),
        _ => mode,
    };

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
