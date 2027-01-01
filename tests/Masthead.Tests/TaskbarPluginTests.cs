using System.Runtime.CompilerServices;
using Masthead.Core.Content;
using Masthead.Core.Plugins;
using Masthead.Taskbar;

namespace Masthead.Tests;

public class TaskbarPluginTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private static BarReading Bar(double? value, BarState state = BarState.Normal, string key = "a") => new(key, value, state);

    private static TrackResult At(JobTracker tracker, double seconds, params BarReading[] bars) => tracker.Update(bars, S(seconds), indeterminate: false, hideStuck: true);

    [Theory]
    [InlineData("", BarState.Normal)]
    [InlineData(null, BarState.Normal)]
    [InlineData("Paused", BarState.Paused)]
    [InlineData("Duraklatıldı", BarState.Paused)]
    [InlineData("Error", BarState.Error)]
    [InlineData("Hata", BarState.Error)]
    [InlineData("Angehalten", BarState.Stopped)]
    public void State_comes_from_the_name_of_the_bar(string? name, BarState state) => Assert.Equal(state, BarStates.Parse(name));

    [Theory]
    [InlineData(0.3999908444471572, 0.4)]
    [InlineData(0.99996, 0.9999)]
    [InlineData(1, 1)]
    [InlineData(double.NaN, 0)]
    [InlineData(-1, 0)]
    public void Value_is_cleaned_of_float_noise(double raw, double value) => Assert.Equal(value, BarStates.Fraction(raw, 1));

    [Theory]
    [InlineData(0.9, true)]
    [InlineData(0.97, true)]
    [InlineData(0.89, false)]
    public void A_bar_that_vanishes_near_the_end_has_finished(double last, bool done)
    {
        var tracker = new JobTracker();
        At(tracker, 0, Bar(0.1));
        At(tracker, 40, Bar(last));
        // Bir anlık kayboluş bitiş sayılmaz.
        Assert.Empty(At(tracker, 41).Events);
        Assert.True(tracker.Pending);
        var events = At(tracker, 43).Events;
        Assert.Equal(done, events.Count == 1);
        if (done)
            Assert.Equal((JobEventKind.Done, S(40)), (events[0].Kind, events[0].Job.Elapsed));
        Assert.False(tracker.Pending);
        Assert.Empty(At(tracker, 50).Events);
    }

    [Theory]
    [InlineData(BarState.Paused)]
    [InlineData(BarState.Error)]
    public void A_job_resumed_and_finished_between_two_looks_is_finished(BarState before)
    {
        var tracker = new JobTracker();
        At(tracker, 0, Bar(0.5));
        At(tracker, 30, Bar(0.9, before));
        At(tracker, 31, Bar(1));
        Assert.Equal(JobEventKind.Done, Assert.Single(At(tracker, 34).Events).Kind);
    }

    [Fact]
    public void A_full_bar_is_finished_once_even_if_it_stays()
    {
        var tracker = new JobTracker();
        At(tracker, 0, Bar(0.5));
        Assert.Empty(At(tracker, 1, Bar(1)).Visible);
        Assert.Equal(JobEventKind.Done, Assert.Single(At(tracker, 4, Bar(1)).Events).Kind);
        Assert.Empty(At(tracker, 10, Bar(1)).Events);
        // Hiç sürerken görülmemiş dolu çubuk iş değildir.
        var fresh = new JobTracker();
        At(fresh, 0, Bar(1));
        Assert.Empty(At(fresh, 5).Events);
    }

    [Fact]
    public void A_full_red_bar_has_failed_not_finished()
    {
        var tracker = new JobTracker();
        At(tracker, 0, Bar(0.95));
        var failed = At(tracker, 1, Bar(1, BarState.Error));
        Assert.Equal((JobEventKind.Failed, 1.0), (Assert.Single(failed.Events).Kind, failed.Visible[0].Progress));
        At(tracker, 2);
        Assert.Empty(At(tracker, 9).Events);
    }

    [Fact]
    public void A_bar_that_returns_at_once_is_the_same_job()
    {
        var tracker = new JobTracker();
        At(tracker, 0, Bar(0.95));
        At(tracker, 1);
        var back = At(tracker, 2, Bar(0.96));
        Assert.Empty(back.Events);
        Assert.Equal(S(2), back.Visible[0].Elapsed);
    }

    [Theory]
    [InlineData(BarState.Error)]
    [InlineData(BarState.Paused)]
    public void A_failed_or_paused_bar_that_vanishes_has_not_finished(BarState state)
    {
        var tracker = new JobTracker();
        At(tracker, 0, Bar(0.5));
        At(tracker, 1, Bar(0.95, state));
        At(tracker, 2);
        Assert.Empty(At(tracker, 9).Events);
    }

    [Fact]
    public void Errors_and_pauses_are_told_once_per_change()
    {
        var tracker = new JobTracker();
        At(tracker, 0, Bar(0.5));
        Assert.Equal(JobEventKind.Failed, Assert.Single(At(tracker, 1, Bar(0.5, BarState.Error)).Events).Kind);
        Assert.Empty(At(tracker, 2, Bar(0.5, BarState.Error)).Events);
        At(tracker, 3, Bar(0.5));
        Assert.Equal(JobEventKind.Paused, Assert.Single(At(tracker, 4, Bar(0.5, BarState.Paused)).Events).Kind);
        // Sonradan hatayla ortaya çıkan haber verilir, açılışta zaten hatalı olan verilmez.
        Assert.Single(At(tracker, 5, Bar(0.5, BarState.Paused), Bar(0.2, BarState.Error, "b")).Events);
        Assert.Empty(At(new JobTracker(), 0, Bar(0.2, BarState.Error)).Events);
    }

    [Fact]
    public void Remaining_time_comes_from_the_observed_speed()
    {
        var tracker = new JobTracker();
        Assert.Null(At(tracker, 0, Bar(0.1)).Visible[0].Remaining);
        Assert.Null(At(tracker, 5, Bar(0.15)).Visible[0].Remaining);
        Assert.Equal(80, At(tracker, 10, Bar(0.2)).Visible[0].Remaining!.Value.TotalSeconds, 1);
        // Geri giden çubuk yeni bir aşamadır; duran veya duraklayan işte süre yazılmaz.
        Assert.Null(At(tracker, 11, Bar(0.05)).Visible[0].Remaining);
        At(tracker, 30, Bar(0.5));
        Assert.Null(At(tracker, 31, Bar(0.5, BarState.Paused)).Visible[0].Remaining);
        Assert.Null(At(tracker, 32, Bar(0.5)).Visible[0].Remaining);
        At(tracker, 50, Bar(0.6));
        Assert.NotNull(At(tracker, 60, Bar(0.6)).Visible[0].Remaining);
        Assert.Null(At(tracker, 120, Bar(0.6)).Visible[0].Remaining);
    }

    [Fact]
    public void An_unmoving_bar_is_hidden_but_not_a_paused_one()
    {
        var tracker = new JobTracker();
        At(tracker, 0, Bar(0.5), Bar(0.5, BarState.Paused, "b"));
        var later = At(tracker, 301, Bar(0.5), Bar(0.5, BarState.Paused, "b"));
        Assert.Equal("b", Assert.Single(later.Visible).Key);
        Assert.Equal(2, tracker.Update([Bar(0.5), Bar(0.5, BarState.Paused, "b")], S(302), false, hideStuck: false).Visible.Count);
        // Gizlenen çubuk hareket edince geri gelir.
        Assert.Equal(2, At(tracker, 303, Bar(0.6), Bar(0.5, BarState.Paused, "b")).Visible.Count);
    }

    [Fact]
    public void Jobs_without_a_percentage_show_only_when_asked_or_after_one()
    {
        var tracker = new JobTracker();
        Assert.Empty(At(tracker, 0, Bar(null)).Visible);
        Assert.Single(tracker.Update([Bar(null)], S(1), indeterminate: true, true).Visible);
        At(tracker, 2);
        Assert.Empty(At(tracker, 9).Events);
        At(tracker, 10, Bar(0.95));
        var busy = At(tracker, 11, Bar(null));
        Assert.Null(Assert.Single(busy.Visible).Progress);
        At(tracker, 12);
        Assert.Equal(JobEventKind.Done, Assert.Single(At(tracker, 20).Events).Kind);
    }

    [Fact]
    public void Lost_taskbar_forgets_without_notices()
    {
        var tracker = new JobTracker();
        At(tracker, 0, Bar(0.95));
        tracker.Clear();
        At(tracker, 1);
        Assert.Empty(At(tracker, 9).Events);
    }

    private static readonly TaskbarWords Words = new(n => $"{n} jobs", "Show", "Paused", "Error", "Busy", "Done", "Failed",
        t => $"{(int)t.TotalMinutes} min left", t => $"for {(int)t.TotalMinutes} min", t => $"took {(int)t.TotalMinutes} min");
    private static readonly IslandIcon Icon = new("\uE896");
    private static readonly ContentOptions All = new(State: true, Eta: true, Elapsed: true, Focus: true);

    private static Job Job(string key, double? progress, BarState state = BarState.Normal, double elapsed = 0, double? left = null) =>
        new(key, progress, state, state == BarState.Stopped ? "Angehalten" : null, S(elapsed), left is { } l ? S(l) : null);

    private static IslandContent? Build(ContentOptions options, params Job[] jobs) =>
        TaskbarContent.Build(TaskbarContent.Lines(jobs, j => (j.Key.ToUpperInvariant(), Icon), Words, options), Words, options.Focus);

    [Fact]
    public void One_job_fills_the_page_with_its_details_and_a_button()
    {
        Assert.Null(Build(All));
        var one = Build(All, Job("a", 0.57, elapsed: 120, left: 90))!;
        Assert.Equal((TaskbarContent.Id, "A", "57 · 1 min left · for 2 min", 0.57), (one.Id, one.Title, Digits(one.Text), one.Progress));
        Assert.Equal("a", TaskbarContent.KeyOfAction(Assert.Single(one.Actions!).Id));
        var plain = Build(new(false, false, false, false), Job("a", 0.5, BarState.Error, 120, 90))!;
        Assert.Equal("50", Digits(plain.Text));
        Assert.Null(plain.Actions);
        Assert.Equal("50 · Angehalten", Digits(Build(All, Job("a", 0.5, BarState.Stopped))!.Text));
        Assert.Equal("Busy", Build(All, Job("a", null))!.Text);
        Assert.Null(TaskbarContent.KeyOfAction("something"));
    }

    private static string? Digits(string? text) => text?.Replace("%", "", StringComparison.Ordinal);

    [Fact]
    public void Many_jobs_become_clickable_rows()
    {
        var two = Build(All, Job("a", 0.5, BarState.Paused), Job("b", null))!;
        Assert.Equal(("2 jobs", 0.5), (two.Title, two.Progress));
        Assert.Equal(("A", "Paused", "a"), (two.Rows![0].Label, two.Rows[0].Note, TaskbarContent.KeyOfAction(two.Rows[0].Action!)));
        Assert.Equal(("Busy", null), (two.Rows[1].Text, two.Rows[1].Value));
        Assert.All(Build(All with { Focus = false }, Job("a", 0.5), Job("b", 0.1))!.Rows!, r => Assert.Null(r.Action));
        Assert.NotNull(ContentRules.Normalize(two));
    }

    [Fact]
    public void Same_lines_are_equal_so_nothing_is_published_twice()
    {
        Job[] jobs = [Job("a", 0.5, elapsed: 61)];
        var first = TaskbarContent.Lines(jobs, _ => ("A", Icon), Words, All);
        Assert.Equal(first, TaskbarContent.Lines([jobs[0] with { Elapsed = S(62) }], _ => ("A", Icon), Words, All));
    }

    [Fact]
    public void Notices_have_their_own_ids_and_a_button()
    {
        var done = TaskbarContent.Notice(new(JobEventKind.Done, Job("a", 0.95, elapsed: 180)), "A", Icon, Words, All);
        Assert.Equal(("done-a", "A", "Done · took 3 min"), (done.Id, done.Title, done.Text));
        Assert.Equal("a", TaskbarContent.KeyOfAction(done.Actions![0].Id));
        var failed = TaskbarContent.Notice(new(JobEventKind.Failed, Job("a", 0.4, BarState.Error)), "A", Icon, Words, All with { Focus = false });
        Assert.Equal(("error-a", "Failed · 40", null), (failed.Id, Digits(failed.Text), failed.Actions));
        Assert.Equal("pause-a", TaskbarContent.Notice(new(JobEventKind.Paused, Job("a", 0.4)), "A", Icon, Words, All).Id);
    }

    [Theory]
    [InlineData(JobEventKind.Done, 10, false, false)]
    [InlineData(JobEventKind.Done, 10, true, true)]
    [InlineData(JobEventKind.Done, 30, false, true)]
    [InlineData(JobEventKind.Failed, 1, false, true)]
    public void Short_jobs_finish_quietly_unless_asked(JobEventKind kind, double elapsed, bool shortJobs, bool wanted)
    {
        var e = new JobEvent(kind, Job("a", 0.95, elapsed: elapsed));
        Assert.Equal(wanted, TaskbarContent.Wanted(e, done: true, failed: true, paused: false, shortJobs));
        Assert.False(TaskbarContent.Wanted(e, false, false, false, shortJobs));
    }

    [Fact]
    public void Window_of_the_program_is_found_by_app_id_then_by_path()
    {
        WindowInfo[] windows =
        [
            new(1, null, @"C:\x\other.exe", "W"),
            new(2, null, @"C:\Apps\Tool.exe", "W"),
            new(3, "Chrome", @"C:\c\chrome.exe", "W"),
            new(4, null, @"C:\Windows\explorer.exe", "Shell_TrayWnd"),
            new(5, null, @"C:\Windows\explorer.exe", "OperationStatusWindow"),
        ];
        Assert.Equal(3, WindowPick.Choose(windows, "Appid: Chrome", null));
        Assert.Equal(2, WindowPick.Choose(windows, @"Appid: c:\apps\tool.exe", @"c:\apps\tool.exe"));
        Assert.Equal(5, WindowPick.Choose(windows, "Appid: Microsoft.Windows.Explorer", null));
        Assert.Equal(0, WindowPick.Choose(windows, "Appid: Missing", null));
    }

    private static string Folder([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src/Plugins/Masthead.Taskbar"));

    [Fact]
    public void Every_setting_is_read_by_the_code_and_fits_the_island_limit()
    {
        string json = File.ReadAllText(Path.Combine(Folder(), "plugin.json"));
        var manifest = PluginManifest.Parse(json, "taskbar");
        Assert.Equal("1.3", manifest.Version);
        string code = File.ReadAllText(Path.Combine(Folder(), "TaskbarModule.cs"));
        var declared = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("settings").EnumerateArray().Select(s => s.GetProperty("id").GetString()!).ToArray();
        // Ada fazlasını okumaz.
        Assert.Equal(declared, manifest.Settings.Select(s => s.Id));
        Assert.All(declared, id => Assert.Contains($"IsOn(\"{id}\")", code, StringComparison.Ordinal));
    }
}
