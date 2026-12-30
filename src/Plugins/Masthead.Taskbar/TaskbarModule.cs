using System.Collections.Concurrent;
using System.Diagnostics;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Modules;

namespace Masthead.Taskbar;

/// <summary>Görev çubuğunda ilerleme gösteren programların yüzdesi. Süren iş yokken görünmez.</summary>
public sealed class TaskbarModule : IIslandModule
{
    private static readonly TimeSpan Busy = TimeSpan.FromSeconds(1), Idle = TimeSpan.FromSeconds(10), Recheck = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan NoticeTime = TimeSpan.FromSeconds(6), PauseTime = TimeSpan.FromSeconds(3);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly ConcurrentDictionary<string, (string AutomationId, string Name, IslandIcon? Icon)> _programs = new();
    private IIslandContext? _context;

    public string Id => "taskbar";

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        using var taskbar = new TaskbarReader(Wake);
        var tracker = new JobTracker();
        var clock = Stopwatch.StartNew();
        IReadOnlyList<TaskbarLine> shown = [];
        bool shownFocus = false, shownBubble = false, busy = false, woken = true;
        long checkedAt = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            // Olay gelmese de (ör. Explorer yeniden başladı) arada bir bakılır.
            if (woken || busy || Stopwatch.GetElapsedTime(checkedAt) >= Recheck)
            {
                checkedAt = Stopwatch.GetTimestamp();
                var words = Words();
                var options = new ContentOptions(context.IsOn("state"), context.IsOn("eta"), context.IsOn("elapsed"), context.IsOn("focus"));
                IReadOnlyList<TaskbarLine> lines = [];
                if (taskbar.Read(context.IsOn("other-screens")) is { } buttons)
                {
                    foreach (var button in buttons)
                        Remember(button);
                    var result = tracker.Update([.. buttons.Select(b => b.Bar)], clock.Elapsed, context.IsOn("indeterminate"), context.IsOn("hide-stuck"));
                    foreach (var e in result.Events)
                        Notify(context, e, words, options);
                    lines = TaskbarContent.Lines(result.Visible, job => (_programs[job.Key].Name, _programs[job.Key].Icon), words, options);
                }
                else
                {
                    tracker.Clear();
                }
                bool bubble = context.IsOn("bubble");
                if (!lines.SequenceEqual(shown) || options.Focus != shownFocus || bubble != shownBubble)
                {
                    (shown, shownFocus, shownBubble) = (lines, options.Focus, bubble);
                    if (TaskbarContent.Build(lines, words, options.Focus) is { } content)
                        context.Publish(bubble ? content.InBubble() : content);
                    else
                        context.Remove(TaskbarContent.Id);
                }
                busy = lines.Count > 0 || tracker.Pending;
            }
            // Çubuk saniyede onlarca kez değişebilir; ada en çok saniyede bir yenilenir.
            await Task.Delay(Busy, ct).ConfigureAwait(false);
            woken = !busy && await _wake.WaitAsync(Idle, ct).ConfigureAwait(false);
        }
    }

    private void Notify(IIslandContext context, JobEvent e, TaskbarWords words, ContentOptions options)
    {
        if (!TaskbarContent.Wanted(e, context.IsOn("done-notice"), context.IsOn("error-notice"), context.IsOn("pause-notice"), context.IsOn("short-jobs")))
            return;
        var program = _programs[e.Job.Key];
        // Kullanıcı programa bakıyorsa haber vermeye gerek yok.
        if (context.IsOn("skip-front") && ProgramWindows.IsInFront(program.AutomationId))
            return;
        bool pause = e.Kind == JobEventKind.Paused;
        context.Notify(TaskbarContent.Notice(e, program.Name, program.Icon, words, options), pause ? PauseTime : NoticeTime, transient: pause);
    }

    private void Remember(ButtonBar button)
    {
        if (_programs.ContainsKey(button.Bar.Key))
            return;
        var (name, icon) = AppIcons.OfProgram(button.AutomationId);
        _programs[button.Bar.Key] = (button.AutomationId, name ?? TaskbarText.Name(button.Label), icon);
    }

    private static TaskbarWords Words() => new(
        n => Texts.Count("count", n),
        Texts.Get("show"),
        Texts.Get("state.paused"),
        Texts.Get("state.error"),
        Texts.Get("state.busy"),
        Texts.Get("done"),
        Texts.Get("failed"),
        left => left < TimeSpan.FromMinutes(1) ? Texts.Get("left.soon")
            : Texts.Format("left", ("time", Phrases.HoursAndMinutes((int)Math.Ceiling(left.TotalMinutes)))),
        running => Texts.Format("running", ("time", Phrases.HoursAndMinutes((int)running.TotalMinutes))),
        took => Texts.Format("took", ("time", Phrases.HoursAndMinutes((int)took.TotalMinutes))));

    private void Wake()
    {
        try
        {
            if (_wake.CurrentCount == 0)
                _wake.Release();
        }
        catch (SemaphoreFullException) // İki olay aynı anda geldi.
        {
        }
    }

    public Task OnSettingsAsync(CancellationToken ct)
    {
        Wake();
        return Task.CompletedTask;
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        if (_context is { } context && context.IsOn("focus") && TaskbarContent.KeyOfAction(actionId) is { } key
            && _programs.TryGetValue(key, out var program))
        {
            if (!ProgramWindows.BringForward(program.AutomationId))
                context.Log("No window could be brought forward for the clicked job.");
            if (contentId != TaskbarContent.Id)
                context.Remove(contentId);
        }
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
