using System.Globalization;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Progress;

namespace Masthead.Steam;

public sealed record DownloadView(int App, string Name, SteamManifest Manifest, SteamStart Start, DownloadRun? Run, IslandIcon? Icon = null);

public sealed record DownloadOptions(bool Size, bool Estimate, bool Speed, bool InBytes, bool TimeLeft, bool OpenButton, IslandAction? After = null);

/// <summary>İndirme sayfası. Tahmin edilen değerlerin başında "~" durur.</summary>
public static class DownloadContent
{
    public const string OpenAction = "downloads";
    private static readonly IslandIcon Glyph = new("\uE896");

    private sealed record Line(string Id, string Name, double? Progress, string? Percent, string Note, IslandIcon Icon);

    /// <returns>Süren indirme yoksa <c>null</c>.</returns>
    public static IslandContent? Build(IReadOnlyList<DownloadView> views, DownloadOptions options, DateTime now)
    {
        if (views.Count == 0)
            return null;
        Line[] lines = [.. views.Select(v => Describe(v, options, now))];
        IslandAction[] buttons = [.. new[] { options.OpenButton ? new IslandAction(OpenAction, Texts.Get("steam.open")) : null, options.After }.OfType<IslandAction>()];
        IslandAction[]? actions = buttons.Length > 0 ? buttons : null;
        if (lines is [var only])
        {
            string? text = string.Join(" · ", new[] { only.Percent, only.Note }.Where(t => !string.IsNullOrEmpty(t)));
            return new IslandContent(ProgressItem.ContentId, only.Name, text.Length > 0 ? text : null, only.Icon, only.Progress, actions);
        }
        double[] known = [.. lines.Select(l => l.Progress).OfType<double>()];
        return new IslandContent(ProgressItem.ContentId, Texts.Count("count", lines.Length), Icon: Glyph, Actions: actions,
            Progress: known.Length == 0 ? null : Floor(known.Average()),
            Rows: [.. lines.Select(l => new IslandRow(l.Id, l.Name, l.Percent ?? "", l.Progress ?? 0, l.Icon, l.Note.Length > 0 ? l.Note : null))]);
    }

    /// <summary>Aynı içerik yeniden yayınlanmasın.</summary>
    public static bool Same(IslandContent? a, IslandContent? b) => a is null || b is null ? a == b
        : a with { Rows = null, Actions = null } == b with { Rows = null, Actions = null }
            && (a.Rows ?? []).SequenceEqual(b.Rows ?? []) && (a.Actions ?? []).SequenceEqual(b.Actions ?? []);

    private static Line Describe(DownloadView view, DownloadOptions options, DateTime now)
    {
        var manifest = view.Manifest;
        long total = Math.Max(manifest.ToDownload, view.Start.Total);
        view.Run?.Observe(manifest.Downloaded, now);
        var state = view.Run?.Estimate(now) ?? default;

        double? progress = null;
        var note = new List<string>();
        bool estimated = false;
        if (total <= 0)
        {
            var item = manifest.ToItem(view.App, view.Start);
            progress = item.Progress;
            note.Add(item.Note!);
        }
        else
        {
            long? done = state.Done is { } d && (options.Estimate || !state.Estimated) ? d
                : manifest.Downloaded > view.Start.Done ? Math.Min(manifest.Downloaded, total) : null;
            estimated = done is not null && done == state.Done && state.Estimated;
            progress = done is { } known ? Math.Clamp((double)known / total, 0, 1) : null;
            if (options.Size)
                note.Add(done is { } size ? (estimated ? "~" : "") + SteamManifest.Size(size, total)
                    : Texts.Format("steam.downloading", ("size", SteamManifest.Size(total))));
        }
        if (options.Speed && state.Mbps > 0)
            note.Add((options.InBytes ? state.Mbps / 8 : state.Mbps).ToString("0.0", Language.Culture) + (options.InBytes ? " MB/s" : " Mbps"));
        if (options.TimeLeft && state.Left is { } left)
            note.Add(Texts.Format("steam.left", ("time", Phrases.HoursAndMinutes((int)Math.Max(1, Math.Ceiling(left.TotalMinutes))))));

        double? shown = progress is { } p ? Floor(p) : null;
        string? percent = shown is { } s ? (estimated ? "~" : "") + Phrases.Percent((int)Math.Round(s * 100)) : null;
        return new(string.Create(CultureInfo.InvariantCulture, $"steam-{view.App}"), view.Name, shown, percent, string.Join(" · ", note), view.Icon ?? Glyph);
    }

    private static double Floor(double progress) => Math.Floor(progress * 100) / 100;
}
