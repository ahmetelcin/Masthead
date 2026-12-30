using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Taskbar;

/// <summary>Eklentinin metinleri; dil dosyalarını okuyan taraf verir.</summary>
public sealed record TaskbarWords(Func<int, string> Many, string Show, string Paused, string Error, string Busy, string Done, string Failed,
    Func<TimeSpan, string> Left, Func<TimeSpan, string> Running, Func<TimeSpan, string> Took);

public sealed record ContentOptions(bool State, bool Eta, bool Elapsed, bool Focus);

/// <summary>Ekranda görünecek bir iş. Eşitse ada yeniden yayın almaz.</summary>
public sealed record TaskbarLine(string Key, string Name, string Value, string? Note, double? Progress, IslandIcon Icon);

public static class TaskbarContent
{
    public const string Id = "progress";
    private const string Open = "open:";
    /// <summary>Daha kısa işlerin bitişi ayrıca istenmedikçe haber verilmez.</summary>
    private static readonly TimeSpan Short = TimeSpan.FromSeconds(30), Minute = TimeSpan.FromMinutes(1);
    private static readonly IslandIcon Glyph = new("\uE896");

    public static IReadOnlyList<TaskbarLine> Lines(IReadOnlyList<Job> jobs, Func<Job, (string Name, IslandIcon? Icon)> program, TaskbarWords words, ContentOptions options) =>
        [.. jobs.Select(job =>
        {
            var (name, icon) = program(job);
            string? state = !options.State ? null : job.State switch
            {
                BarState.Paused => words.Paused,
                BarState.Error => words.Error,
                BarState.Stopped => job.StateName,
                _ => null,
            };
            string? left = options.Eta && job.Remaining is { } r ? words.Left(r) : null;
            string? running = options.Elapsed && job.Elapsed >= Minute ? words.Running(job.Elapsed) : null;
            double? progress = job.Progress is { } p ? Whole(p) / 100.0 : null;
            return new TaskbarLine(job.Key, name, job.Progress is { } v ? Phrases.Percent(Whole(v)) : words.Busy, Join(state, left, running), progress, icon ?? Glyph);
        })];

    /// <returns>Süren iş yoksa <c>null</c>.</returns>
    public static IslandContent? Build(IReadOnlyList<TaskbarLine> lines, TaskbarWords words, bool focus)
    {
        if (lines.Count == 0)
            return null;
        if (lines is [var only])
            return new IslandContent(Id, only.Name, Join(only.Value, only.Note), only.Icon, only.Progress, Actions(only.Key, words, focus));
        double[] known = [.. lines.Select(l => l.Progress).OfType<double>()];
        return new IslandContent(Id, words.Many(lines.Count), Icon: Glyph,
            Progress: known.Length == 0 ? null : Math.Floor(known.Average() * 100 + 1e-6) / 100,
            Rows: [.. lines.Select(l => new IslandRow(l.Key, l.Name, l.Value, l.Progress, l.Icon, l.Note, focus ? Open + l.Key : null))]);
    }

    public static bool Wanted(JobEvent e, bool done, bool failed, bool paused, bool shortJobs) => e.Kind switch
    {
        JobEventKind.Done => done && (shortJobs || e.Job.Elapsed >= Short),
        JobEventKind.Failed => failed,
        _ => paused,
    };

    /// <summary>Bildirimin kimliği sayfanınkinden ayrıdır: sayfa kalkınca bildirim kalır.</summary>
    public static IslandContent Notice(JobEvent e, string name, IslandIcon? icon, TaskbarWords words, ContentOptions options)
    {
        var (prefix, text) = e.Kind switch
        {
            JobEventKind.Done => ("done-", Join(words.Done, options.Elapsed && e.Job.Elapsed >= Minute ? words.Took(e.Job.Elapsed) : null)),
            JobEventKind.Failed => ("error-", Join(words.Failed, At(e.Job))),
            _ => ("pause-", Join(words.Paused, At(e.Job))),
        };
        return new IslandContent(prefix + e.Job.Key, name, text, icon ?? Glyph, Actions: Actions(e.Job.Key, words, options.Focus));
    }

    /// <returns>Açılacak işin anahtarı; başka bir eylemse <c>null</c>.</returns>
    public static string? KeyOfAction(string actionId) => actionId.StartsWith(Open, StringComparison.Ordinal) ? actionId[Open.Length..] : null;

    private static IslandAction[]? Actions(string key, TaskbarWords words, bool focus) => focus ? [new IslandAction(Open + key, words.Show)] : null;

    private static string? At(Job job) => job.Progress is { } p ? Phrases.Percent(Whole(p)) : null;

    /// <summary>0.57 * 100 = 56.999… olmasın.</summary>
    private static int Whole(double progress) => (int)Math.Floor(progress * 100 + 1e-6);

    private static string? Join(params ReadOnlySpan<string?> parts)
    {
        string? joined = null;
        foreach (string? part in parts)
        {
            if (part is not null)
                joined = joined is null ? part : $"{joined} · {part}";
        }
        return joined;
    }
}
