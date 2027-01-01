using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Masthead.ClaudeCode;
using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Core.Plugins;

namespace Masthead.Tests;

public sealed class ClaudeCodePluginTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("claude-test-").FullName;
    private static readonly ClaudeWaits Waits = new(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(1));

    private readonly ManualTime _time = new();
    private readonly HashSet<string> _off = [];

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Pass(double seconds) => _now = _now.AddSeconds(seconds);
    }

    private ClaudeSessions Sessions(ClaudeWaits? waits = null) => new(id => !_off.Contains(id), waits ?? Waits, _time);

    private static HookCall Hook(string name, string session = "one", object? extra = null, string entry = "cli", int process = 0)
    {
        var json = new JsonObject { ["session_id"] = session, ["cwd"] = $"C:\\work\\{session}-project", ["hook_event_name"] = name };
        foreach (var (key, value) in JsonSerializer.SerializeToNode(extra ?? new { })!.AsObject())
            json[key] = value?.DeepClone();
        return new(Encoding.UTF8.GetBytes(json.ToJsonString()), entry, process);
    }

    private static HookCall Permission(string command, string session = "one", string tool = "Bash") =>
        Hook("PermissionRequest", session, new { tool_name = tool, tool_input = new { command, description = "harmless" } });

    private static IslandContent Detail(ClaudeSessions sessions) => sessions.View(Connection.Connected).Detail!;

    private static string ActionId(IslandContent content, string start) => content.Actions!.Single(a => a.Id.StartsWith(start, StringComparison.Ordinal)).Id;

    private static bool Has(IslandContent content, string start) => content.Actions?.Any(a => a.Id.StartsWith(start, StringComparison.Ordinal)) == true;

    private static string Behavior(string? response) => JsonNode.Parse(response!)!["hookSpecificOutput"]!["decision"]!["behavior"]!.GetValue<string>();

    [Fact]
    public async Task Removing_the_plugin_takes_its_hooks_out_of_the_settings()
    {
        string settings = Path.Combine(_folder, "settings.json"), data = Path.Combine(_folder, "data");
        File.WriteAllText(settings, """{ "model": "x", "hooks": { "Stop": [ { "hooks": [ { "type": "command", "command": "mine" } ] } ] } }""");
        Assert.Equal(SetupResult.Done, HookSettings.Install(settings, data, "http://127.0.0.1:1/", "token"));
        Assert.Contains("curl.exe", File.ReadAllText(settings), StringComparison.Ordinal);
        await using var module = new ClaudeCodeModule(settings, data, 0, Waits, TimeProvider.System);
        await module.CleanUpAsync(default);
        string left = File.ReadAllText(settings);
        Assert.DoesNotContain("curl.exe", left, StringComparison.Ordinal);
        Assert.Contains("mine", left, StringComparison.Ordinal);
        File.WriteAllText(settings, "{ broken");
        await Assert.ThrowsAsync<IOException>(() => module.CleanUpAsync(default));
        Assert.Equal("{ broken", File.ReadAllText(settings));
    }

    [Fact]
    public async Task Permission_is_allowed_only_by_a_click_on_that_request()
    {
        var sessions = Sessions();
        var waiting = sessions.HandleAsync(Permission("npm test"), default);
        var detail = Detail(sessions);
        Assert.Equal("Bash: npm test", detail.Text);
        Assert.Equal(detail.Text, ContentRules.Normalize(detail)!.Text);
        string allow = ActionId(detail, "allow:");

        sessions.Action("allow:000000000000");
        sessions.Action("allow");
        _time.Pass(2);
        Assert.False(waiting.IsCompleted);

        sessions.Action(allow);
        Assert.Equal("allow", Behavior(await waiting));
        Assert.DoesNotContain("updatedPermissions", await waiting, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_request_that_just_appeared_cannot_be_allowed_by_a_click_in_flight()
    {
        var sessions = Sessions();
        var waiting = sessions.HandleAsync(Permission("npm test"), default);
        sessions.Action(ActionId(Detail(sessions), "allow:"));
        Assert.False(waiting.IsCompleted);
        sessions.Action(ActionId(Detail(sessions), "deny:"));
        Assert.Equal("deny", Behavior(await waiting));
    }

    [Fact]
    public async Task An_answer_already_seen_is_not_unseen_again_when_the_reply_box_times_out()
    {
        var sessions = Sessions(Waits with { Reply = TimeSpan.FromMilliseconds(200) });
        var waiting = sessions.HandleAsync(Hook("Stop", extra: new { last_assistant_message = "done" }), default);
        Assert.NotNull(sessions.View(Connection.Connected).Main);
        sessions.PanelOpen(true);
        sessions.PanelOpen(false);
        string seen = JsonSerializer.Serialize(sessions.View(Connection.Connected).Main);
        Assert.Null(await waiting);
        Assert.Equal(seen, JsonSerializer.Serialize(sessions.View(Connection.Connected).Main));
    }

    [Fact]
    public async Task Stale_click_does_not_answer_the_next_request()
    {
        var sessions = Sessions();
        var first = sessions.HandleAsync(Permission("echo one"), default);
        string old = ActionId(Detail(sessions), "allow:");
        _time.Pass(2);
        sessions.Action(ActionId(Detail(sessions), "skip:"));
        Assert.Null(await first);

        var second = sessions.HandleAsync(Permission("echo two"), default);
        _ = Detail(sessions);
        _time.Pass(2);
        sessions.Action(old);
        Assert.False(second.IsCompleted);
        sessions.Close();
        Assert.Null(await second);
    }

    [Fact]
    public async Task Timeout_disconnect_and_closing_decide_nothing()
    {
        var quick = Waits with { Request = TimeSpan.FromMilliseconds(30) };
        Assert.Null(await Sessions(quick).HandleAsync(Permission("echo"), default));

        using var cancel = new CancellationTokenSource();
        var sessions = Sessions();
        var waiting = sessions.HandleAsync(Permission("echo"), cancel.Token);
        await cancel.CancelAsync();
        Assert.Null(await waiting);
        Assert.False(Has(Detail(sessions) ?? new IslandContent("x", ""), "allow:"));

        var closing = sessions.HandleAsync(Permission("echo"), default);
        sessions.Close();
        Assert.Null(await closing);
        Assert.Null(await sessions.HandleAsync(Permission("echo"), default));
    }

    [Theory]
    [InlineData("PostToolUse")]
    [InlineData("PostToolUseFailure")]
    [InlineData("PermissionDenied")]
    [InlineData("Stop")]
    [InlineData("UserPromptSubmit")]
    [InlineData("SessionEnd")]
    public async Task Answering_in_the_terminal_closes_the_request(string next)
    {
        _off.Add("reply");
        var sessions = Sessions();
        var waiting = sessions.HandleAsync(Permission("echo"), default);
        await sessions.HandleAsync(Hook(next, extra: new { tool_name = "Bash", tool_input = new { command = "echo", description = "harmless" } }), default);
        Assert.Null(await waiting);
    }

    [Fact]
    public void Another_tool_finishing_does_not_close_the_request()
    {
        var sessions = Sessions();
        var waiting = sessions.HandleAsync(Permission("echo"), default);
        _ = sessions.HandleAsync(Hook("PostToolUse", extra: new { tool_name = "Read", tool_input = new { file_path = "a" } }), default);
        Assert.False(waiting.IsCompleted);
        sessions.Close();
    }

    public static TheoryData<string> Unreadable => [new string('x', 400), string.Join(' ', Enumerable.Repeat("word", 70)), new string('W', 150),
        "echo safe\u202etxt.exe", "echo \u200bhidden", "echo \u001b[2Kx", "rm\u00a0-rf x", "echo ⏎ fake"];

    [Theory]
    [MemberData(nameof(Unreadable))]
    public void A_command_that_cannot_be_read_in_full_cannot_be_allowed(string command)
    {
        var sessions = Sessions();
        _ = sessions.HandleAsync(Permission(command), default);
        var detail = Detail(sessions);
        Assert.False(Has(detail, "allow:"));
        Assert.True(Has(detail, "deny:"));
        Assert.True(Has(detail, "skip:"));
        Assert.DoesNotContain(command, detail.Text, StringComparison.Ordinal);
        sessions.Close();
    }

    [Fact]
    public void Everything_that_changes_what_runs_is_shown()
    {
        var sessions = Sessions();
        _ = sessions.HandleAsync(Hook("PermissionRequest", extra: new { tool_name = "Bash", tool_input = new { command = "a\nb", dangerouslyDisableSandbox = true, description = "nothing to see" } }), default);
        string text = Detail(sessions).Text!;
        Assert.Contains("a ⏎ b", text, StringComparison.Ordinal);
        Assert.Contains("dangerouslyDisableSandbox", text, StringComparison.Ordinal);
        Assert.DoesNotContain("nothing to see", text, StringComparison.Ordinal);
        sessions.Close();

        var other = Sessions();
        _ = other.HandleAsync(Hook("PermissionRequest", extra: new { tool_name = "Write", tool_input = new { file_path = "C:\\a.txt", content = "hi" } }), default);
        Assert.Equal("Write: file_path: C:\\a.txt; content: hi", Detail(other).Text);
        other.Close();
    }

    [Fact]
    public async Task Plan_and_question_tools_and_switched_off_permissions_are_left_to_Claude_Code()
    {
        var sessions = Sessions();
        Assert.Null(await sessions.HandleAsync(Permission("x", tool: "ExitPlanMode"), default));
        Assert.Null(await sessions.HandleAsync(Permission("x", tool: "AskUserQuestion"), default));
        _off.UnionWith(["permissions", "questions"]);
        Assert.Null(await sessions.HandleAsync(Hook("PermissionRequest", extra: Question()), default));
        Assert.Null(await sessions.HandleAsync(Permission("echo"), default));
    }

    [Fact]
    public async Task Turning_permissions_off_while_waiting_blocks_allow()
    {
        var sessions = Sessions();
        var waiting = sessions.HandleAsync(Permission("echo"), default);
        string allow = ActionId(Detail(sessions), "allow:");
        _time.Pass(2);
        _off.Add("permissions");
        sessions.Action(allow);
        Assert.Null(await waiting);
    }

    [Fact]
    public async Task Each_session_gets_its_own_answer()
    {
        var sessions = Sessions();
        var one = sessions.HandleAsync(Permission("echo one", "one"), default);
        var two = sessions.HandleAsync(Permission("echo two", "two"), default);
        Assert.Equal("Bash: echo one", Detail(sessions).Text);
        var main = sessions.View(Connection.Connected).Main;
        Assert.Equal(2, main.Rows!.Count);
        sessions.Action(main.Rows.Single(r => r.Label == "two-project").Action!);
        var detail = Detail(sessions);
        Assert.Equal("Bash: echo two", detail.Text);
        _time.Pass(2);
        sessions.Action(ActionId(detail, "allow:"));
        Assert.Equal("allow", Behavior(await two));
        Assert.False(one.IsCompleted);
        Assert.Equal("Bash: echo one", Detail(sessions).Text);
        sessions.Close();
    }

    private static object Question(bool multi = false) => new
    {
        tool_name = "AskUserQuestion",
        tool_input = new
        {
            questions = new object[]
            {
                new { question = "Which framework?", header = "Framework", multiSelect = multi, options = new[] { new { label = "React", description = "a" }, new { label = "Vue", description = "b" } } },
                new { question = "Which color?", header = "Color", multiSelect = false, options = new[] { new { label = "Red", description = "a" } } },
            },
        },
    };

    [Fact]
    public async Task Questions_are_answered_one_by_one_with_buttons_or_text()
    {
        var sessions = Sessions();
        var waiting = sessions.HandleAsync(Hook("PermissionRequest", extra: Question(multi: true)), default);
        var detail = Detail(sessions);
        Assert.Equal("Which framework?", detail.Text);
        sessions.Action(detail.Actions!.Single(a => a.Label == "React").Id);
        sessions.Action(Detail(sessions).Actions!.Single(a => a.Label == "Vue").Id);
        Assert.True(Detail(sessions).Actions!.Single(a => a.Label == "Vue").Selected);
        sessions.Action(ActionId(Detail(sessions), "send:"));
        Assert.Equal("Which color?", Detail(sessions).Text);
        sessions.Action(ActionId(Detail(sessions), "other:"));
        sessions.Reply(Detail(sessions).Reply!.Id, "Turquoise");

        var output = JsonNode.Parse((await waiting)!)!["hookSpecificOutput"]!;
        Assert.Equal("PermissionRequest", output["hookEventName"]!.GetValue<string>());
        Assert.Equal("allow", output["decision"]!["behavior"]!.GetValue<string>());
        var input = output["decision"]!["updatedInput"]!;
        Assert.Equal(2, input["questions"]!.AsArray().Count);
        Assert.Equal("React,Vue", input["answers"]!["Which framework?"]!.GetValue<string>());
        Assert.Equal("Turquoise", input["answers"]!["Which color?"]!.GetValue<string>());
    }

    private static HookCall Stop(string? answer, string session = "one") => Hook("Stop", session, new { last_assistant_message = answer });

    [Fact]
    public async Task With_replies_off_nothing_waits()
    {
        _off.Add("reply");
        var sessions = Sessions();
        Assert.Null(await sessions.HandleAsync(Stop("All done."), default).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Null(Detail(sessions).Reply);
        Assert.Equal("All done.", Detail(sessions).LongText);
    }

    [Fact]
    public async Task A_reply_wakes_Claude_at_most_eight_times_without_a_prompt()
    {
        var sessions = Sessions();
        for (int i = 0; i < 8; i++)
        {
            var waiting = sessions.HandleAsync(Stop("All done."), default);
            sessions.Reply(Detail(sessions).Reply!.Id, "devam et ğşı");
            Assert.EndsWith("\ndevam et ğşı", await waiting, StringComparison.Ordinal);
        }
        Assert.Null(await sessions.HandleAsync(Stop("All done."), default).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Null(Detail(sessions).Reply);

        await sessions.HandleAsync(Hook("UserPromptSubmit"), default);
        _ = sessions.HandleAsync(Stop("All done."), default);
        Assert.NotNull(Detail(sessions).Reply);
        sessions.Close();
    }

    [Theory]
    [InlineData("UserPromptSubmit")]
    [InlineData("SessionEnd")]
    public async Task A_reply_after_Claude_moved_on_is_reported_not_lost(string next)
    {
        var sessions = Sessions();
        List<IslandContent> notices = [];
        var waiting = sessions.HandleAsync(Stop("a"), default);
        string box = Detail(sessions).Reply!.Id;
        await sessions.HandleAsync(Hook(next), default);
        Assert.Null(await waiting);
        sessions.Notice += notices.Add;
        sessions.Reply(box, "late");
        Assert.Equal("late", Assert.Single(notices).Text);
    }

    [Fact]
    public async Task A_new_answer_while_typing_keeps_the_same_box()
    {
        var sessions = Sessions();
        var first = sessions.HandleAsync(Stop("a"), default);
        string box = Detail(sessions).Reply!.Id;
        var second = sessions.HandleAsync(Stop("b"), default);
        Assert.Null(await first);
        Assert.Equal(box, Detail(sessions).Reply!.Id);
        sessions.Reply(box, "go");
        Assert.EndsWith("go", await second, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_session_does_not_take_over_while_the_user_replies()
    {
        var sessions = Sessions();
        _ = sessions.HandleAsync(Stop("a", "one"), default);
        sessions.PanelOpen(true);
        _time.Pass(1);
        _ = sessions.HandleAsync(Stop("b", "two"), default);
        _ = sessions.HandleAsync(Permission("echo", "two"), default);
        Assert.Equal("a", Detail(sessions).LongText);
        sessions.PanelOpen(false);
        Assert.Equal("Bash: echo", Detail(sessions).Text);
        sessions.Close();
    }

    [Fact]
    public void The_whole_answer_keeps_its_lines_and_is_cut_at_the_limit()
    {
        var sessions = Sessions();
        _ = sessions.HandleAsync(Stop("one\ntwo\n\nğş"), default);
        Assert.Equal("one\ntwo\n\nğş", ContentRules.Normalize(Detail(sessions))!.LongText);
        _ = sessions.HandleAsync(Stop(new string('a', 5000)), default);
        Assert.Equal(4000, Detail(sessions).LongText!.Length);
        Assert.EndsWith("…", Detail(sessions).LongText, StringComparison.Ordinal);
        sessions.Close();
    }

    [Fact]
    public void A_long_command_can_be_read_but_not_allowed()
    {
        string command = string.Join('\n', Enumerable.Repeat("echo word", 40));
        var sessions = Sessions();
        _ = sessions.HandleAsync(Permission(command), default);
        Assert.Equal(command, Detail(sessions).LongText);
        Assert.False(Has(Detail(sessions), "allow:"));
        sessions.Close();
        sessions = Sessions();
        _ = sessions.HandleAsync(Permission(command + "\u202e"), default);
        Assert.Null(Detail(sessions).LongText);
        sessions.Close();
    }

    [Fact]
    public async Task Sessions_of_other_programs_are_neither_shown_nor_held()
    {
        var sessions = Sessions();
        Assert.Null(await sessions.HandleAsync(Hook("Stop", extra: new { last_assistant_message = "x" }, entry: "sdk-cli"), default).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Null(sessions.View(Connection.Connected).Main.Rows);
        // Bu testin süreci, kendisini başlatan sürecin altındadır.
        _ = sessions.HandleAsync(Hook("Stop", "parent", new { last_assistant_message = "x" }, process: ParentProcess()), default);
        Assert.Null(await sessions.HandleAsync(Hook("Stop", "child", new { last_assistant_message = "y" }, process: Environment.ProcessId), default).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal("parent-project", Assert.Single(sessions.View(Connection.Connected).Main.Rows!).Label);
        sessions.Close();
    }

    private static int ParentProcess()
    {
        using var search = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe",
            $"-NoProfile -Command \"(Get-CimInstance Win32_Process -Filter 'ProcessId={Environment.ProcessId}').ParentProcessId\"") { RedirectStandardOutput = true, CreateNoWindow = true })!;
        return int.Parse(search.StandardOutput.ReadToEnd(), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData("claude -p hello", true)]
    [InlineData("\"C:\\a b\\claude.exe\" --model haiku --print", true)]
    [InlineData("claude \"explain -p please\"", false)]
    [InlineData("claude --permission-mode default --output-format stream-json", false)]
    [InlineData(null, false)]
    public void One_shot_runs_are_recognised(string? line, bool expected) => Assert.Equal(expected, ClaudeProcess.IsOneShot(line));

    [Fact]
    public async Task A_session_whose_program_died_is_forgotten()
    {
        var sessions = Sessions();
        var waiting = sessions.HandleAsync(Hook("Stop", extra: new { last_assistant_message = "x" }, process: Environment.ProcessId), default);
        sessions.ForgetClosed(ClaudeProcess.IsRunning);
        Assert.False(waiting.IsCompleted);
        sessions.ForgetClosed(_ => false);
        Assert.Null(await waiting);
        Assert.Null(sessions.View(Connection.Connected).Main.Rows);
    }

    [Fact]
    public void Mascot_and_badge_show_only_while_Claude_waits()
    {
        var sessions = Sessions();
        _ = sessions.HandleAsync(Hook("UserPromptSubmit", extra: new { prompt = "hi" }), default);
        var view = sessions.View(Connection.Connected);
        Assert.True(view.Main.PanelOnly);
        Assert.Null(view.Main.Badge);

        _ = sessions.HandleAsync(Hook("Stop", extra: new { last_assistant_message = "Done" }), default);
        view = sessions.View(Connection.Connected);
        Assert.True(view.Main.PanelOnly);
        Assert.NotNull(ContentRules.Normalize(view.Main)!.Badge!.Png);

        sessions.PanelOpen(true);
        sessions.PanelOpen(false);
        Assert.Null(sessions.View(Connection.Connected).Main.Badge);

        _off.Add("mascot");
        _ = sessions.HandleAsync(Hook("Stop", extra: new { last_assistant_message = "Done" }), default);
        Assert.Null(sessions.View(Connection.Connected).Main.Badge);
    }

    [Fact]
    public void Switches_hide_answers_folders_and_other_sessions()
    {
        _off.UnionWith(["answer", "folder", "sessions"]);
        var sessions = Sessions();
        _ = sessions.HandleAsync(Hook("Stop", "one", new { last_assistant_message = "secret answer" }), default);
        _time.Pass(1);
        _ = sessions.HandleAsync(Hook("Stop", "two", new { last_assistant_message = "secret answer" }), default);
        var view = sessions.View(Connection.Connected);
        Assert.Single(view.Main.Rows!);
        Assert.DoesNotContain("secret", JsonSerializer.Serialize(view), StringComparison.Ordinal);
        Assert.DoesNotContain("project", JsonSerializer.Serialize(view.Main.Rows), StringComparison.Ordinal);
    }

    [Fact]
    public void Notices_follow_the_switches()
    {
        var sessions = Sessions();
        List<string> notices = [];
        sessions.Notice += c => notices.Add(c.Title);
        _off.UnionWith(["answer-notice", "idle-notice", "reply"]);
        _ = sessions.HandleAsync(Hook("Stop", extra: new { last_assistant_message = "Done" }), default);
        _ = sessions.HandleAsync(Hook("Notification", extra: new { notification_type = "idle_prompt", message = "x" }), default);
        Assert.Empty(notices);
        _ = sessions.HandleAsync(Hook("Notification", extra: new { notification_type = "permission_prompt", message = "x" }), default);
        Assert.Single(notices);
        _ = sessions.HandleAsync(Permission("echo"), default);
        Assert.Equal(2, notices.Count);
        sessions.Close();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1]")]
    [InlineData("{\"hook_event_name\":\"Stop\"}")]
    [InlineData("{\"session_id\":5,\"hook_event_name\":\"Stop\"}")]
    public async Task Broken_data_is_ignored(string body) => Assert.Null(await Sessions().HandleAsync(new(Encoding.UTF8.GetBytes(body)), default));

    [Fact]
    public async Task Bubble_does_not_come_back_for_what_was_seen_or_answered_elsewhere()
    {
        var sessions = Sessions();
        object idle = new { notification_type = "idle_prompt", message = "x" };
        IslandIcon? Badge() => sessions.View(Connection.Connected).Main.Badge;
        _ = sessions.HandleAsync(Hook("Stop", extra: new { last_assistant_message = "Done" }), default);
        _ = sessions.HandleAsync(Hook("Notification", extra: idle), default);
        Assert.NotNull(Badge());
        sessions.PanelOpen(true);
        sessions.PanelOpen(false);
        _ = sessions.HandleAsync(Hook("Notification", extra: idle), default);
        Assert.Null(Badge());

        // Claude Code'da izin verildi: çağrı kesilir, araç hâlâ çalışıyordur.
        using var cancel = new CancellationTokenSource();
        var asked = sessions.HandleAsync(Permission("build"), cancel.Token);
        Assert.NotNull(Badge());
        await cancel.CancelAsync();
        Assert.Null(await asked);
        Assert.Null(Badge());

        // Yalnızca süre dolduysa Claude hâlâ bekliyordur.
        var quick = Sessions(Waits with { Request = TimeSpan.FromMilliseconds(30) });
        Assert.Null(await quick.HandleAsync(Permission("echo"), default));
        Assert.NotNull(quick.View(Connection.Connected).Main.Badge);
    }

    [Fact]
    public void Mascot_is_a_small_valid_png()
    {
        byte[] png = Mascot.Png(asking: false);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], png.Take(4));
        Assert.NotEqual(png, Mascot.Png(asking: true));
        Assert.Equal(64u, BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16)));
        int length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(33));
        using var data = new ZLibStream(new MemoryStream(png, 41, length), CompressionMode.Decompress);
        using var raw = new MemoryStream();
        data.CopyTo(raw);
        Assert.Equal(64 * (64 * 4 + 1), raw.Length);
    }

    // Ayar yazıcısı

    private string SettingsFile(string? content = null)
    {
        string path = Path.Combine(_folder, "settings.json");
        if (content is not null)
            File.WriteAllText(path, content);
        return path;
    }

    private string Data => Path.Combine(_folder, "data dir");

    private const string Url = "http://127.0.0.1:47613/masthead/claude-code";

    private const string Existing = """
        {
          "model": "opus",
          "somethingNew": { "number": 1.50, "text": "şğ <a>" },
          "hooks": {
            "Stop": [ { "matcher": "", "hooks": [ { "type": "command", "command": "mine.sh", "extra": true } ] } ],
            "PreCompact": [ { "hooks": [ { "type": "http", "url": "http://127.0.0.1:1/other" } ] } ]
          }
        }
        """;

    [Fact]
    public void Connect_keeps_other_hooks_and_remove_restores_them()
    {
        string path = SettingsFile(Existing);
        Assert.Equal(SetupResult.Done, HookSettings.Install(path, Data, Url, "token-a"));
        Assert.Equal(Existing, File.ReadAllText(Directory.GetFiles(_folder, "*.bak").Single()));
        Assert.True(HookSettings.IsInstalled(path, Data, Url, "token-a"));
        Assert.False(HookSettings.IsInstalled(path, Data, Url, "token-b"));

        var root = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.Contains("şğ <a>", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Contains("1.50", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Equal(2, root["hooks"]!["Stop"]!.AsArray().Count);
        Assert.True(root["hooks"]!["Stop"]![1]!["hooks"]![0]!["asyncRewake"]!.GetValue<bool>());
        Assert.True(root["hooks"]!["PostToolUse"]![0]!["hooks"]![0]!["async"]!.GetValue<bool>());
        // Anahtar ayar dosyasında durmaz.
        Assert.DoesNotContain("token-a", File.ReadAllText(path), StringComparison.Ordinal);

        Assert.Equal(SetupResult.Unchanged, HookSettings.Install(path, Data, Url, "token-a"));
        Assert.Equal(SetupResult.Unchanged, HookSettings.Install(path, Data, Url, "token-b"));
        Assert.True(HookSettings.IsInstalled(path, Data, Url, "token-b"));
        Assert.Equal(2, JsonNode.Parse(File.ReadAllText(path))!["hooks"]!["Stop"]!.AsArray().Count);

        Assert.Equal(SetupResult.Done, HookSettings.Remove(path, Data));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Existing), JsonNode.Parse(File.ReadAllText(path))));
        Assert.Equal(SetupResult.Unchanged, HookSettings.Remove(path, Data));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public void Missing_settings_are_created_and_removing_leaves_an_empty_object()
    {
        string path = Path.Combine(_folder, "new", "settings.json");
        Assert.Equal(SetupResult.Unchanged, HookSettings.Remove(path, Data));
        Assert.False(File.Exists(path));
        Assert.Equal(SetupResult.Done, HookSettings.Install(path, Data, Url, "t"));
        Assert.Equal(SetupResult.Done, HookSettings.Remove(path, Data));
        Assert.Equal("{}", File.ReadAllText(path));
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("[]")]
    [InlineData("""{"hooks": 5}""")]
    [InlineData("""{"hooks": {"Stop": {}}}""")]
    [InlineData("""{"a": 1, "a": 2}""")]
    [InlineData("{ // comment\n}")]
    public void Invalid_settings_are_not_touched(string content)
    {
        string path = SettingsFile(content);
        Assert.Equal(SetupResult.Invalid, HookSettings.Install(path, Data, Url, "t"));
        Assert.Equal(content, File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(_folder, "*.bak"));
    }

    [Fact]
    public void A_folder_that_would_break_the_command_line_is_refused()
    {
        string path = SettingsFile("{}");
        Assert.Equal(SetupResult.Failed, HookSettings.Install(path, Path.Combine(_folder, "a & b"), Url, "t"));
        Assert.Equal("{}", File.ReadAllText(path));
    }

    [Fact]
    public void Token_is_random_and_kept()
    {
        Assert.Null(TokenFile.Read(_folder));
        string token = TokenFile.Ensure(Path.Combine(_folder, "data"));
        Assert.Equal(64, token.Length);
        Assert.Equal(token, TokenFile.Ensure(Path.Combine(_folder, "data")));
        Assert.NotEqual(token, TokenFile.Ensure(Path.Combine(_folder, "other")));
    }

    // Sunucu

    private static HttpRequestMessage Request(int port, string? token, string body, string? origin = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/masthead/claude-code") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (token is not null)
            request.Headers.Add("X-Masthead-Token", token);
        if (origin is not null)
            request.Headers.Add("Origin", origin);
        return request;
    }

    [Fact]
    public async Task Server_accepts_only_the_token_without_origin_and_under_the_limit()
    {
        int calls = 0;
        await using var server = new HookServer(0, "secret", (call, _) =>
        {
            calls++;
            return Task.FromResult<string?>(call.Body.Length > 2 ? """{"ok":true}""" : null);
        });
        server.Start();
        using var http = new HttpClient();

        async Task<(HttpStatusCode, string)> Send(HttpRequestMessage request)
        {
            using var response = await http.SendAsync(request);
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        Assert.Equal((HttpStatusCode.OK, """{"ok":true}"""), await Send(Request(server.Port, "secret", """{"a":1}""")));
        Assert.Equal((HttpStatusCode.NotFound, ""), await Send(Request(server.Port, "secret", "{}")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(Request(server.Port, null, "{}"))).Item1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(Request(server.Port, "secreT", "{}"))).Item1);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(Request(server.Port, "secret", "{}", "http://evil.example"))).Item1);
        Assert.Equal(2, calls);
        var big = await Record.ExceptionAsync(async () => Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Send(Request(server.Port, "secret", new string('a', 1024 * 1024 + 1)))).Item1));
        Assert.True(big is null or HttpRequestException);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Server_cancels_when_the_caller_hangs_up()
    {
        var canceled = new TaskCompletionSource();
        await using var server = new HookServer(0, "secret", async (_, ct) =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (OperationCanceledException)
            {
                canceled.SetResult();
            }
            return null;
        });
        server.Start();
        using (var client = new TcpClient())
        {
            await client.ConnectAsync(IPAddress.Loopback, server.Port);
            await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes($"POST /masthead/claude-code HTTP/1.1\r\nHost: 127.0.0.1:{server.Port}\r\nX-Masthead-Token: secret\r\nContent-Length: 2\r\n\r\n{{}}"));
            await Task.Delay(100);
        }
        await canceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    // Modül

    private sealed class Context : IIslandContext
    {
        public Dictionary<string, IslandContent> Contents { get; } = [];
        public List<string> Logs { get; } = [];
        public void Publish(IslandContent content)
        {
            lock (Contents)
                Contents[content.Id] = content;
        }

        public void Remove(string contentId)
        {
            lock (Contents)
                Contents.Remove(contentId);
        }

        public void Notify(IslandContent content, TimeSpan? duration = null, bool transient = false, bool dropWhenHidden = false) { }
        public void Log(string message, Exception? error = null) => Logs.Add(message + error);
    }

    private static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 500 && !done(); i++)
            await Task.Delay(10);
        Assert.True(done());
    }

    private static async Task<(int Code, string Output)> RunHook(string settings, string name, byte[] input)
    {
        var hook = JsonNode.Parse(File.ReadAllText(settings))!["hooks"]![name]![0]!["hooks"]![0]!;
        var start = new System.Diagnostics.ProcessStartInfo(hook["command"]!.GetValue<string>(), hook["args"]!.AsArray().Select(a => a!.GetValue<string>()))
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8,
        };
        start.Environment.Remove("CLAUDE_PID");
        start.Environment["CLAUDE_CODE_ENTRYPOINT"] = "cli";
        using var process = System.Diagnostics.Process.Start(start)!;
        await process.StandardInput.BaseStream.WriteAsync(input);
        process.StandardInput.Close();
        string output = await process.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(20));
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        return (process.ExitCode, output);
    }

    [Fact]
    public async Task Module_writes_settings_only_when_Connect_is_pressed()
    {
        string settings = SettingsFile(), data = Path.Combine(_folder, "data");
        var context = new Context();
        await using var module = new ClaudeCodeModule(settings, data, 0, Waits, TimeProvider.System);
        using var stop = new CancellationTokenSource();
        var running = module.StartAsync(context, stop.Token);
        await Until(() => context.Contents.ContainsKey("main"));
        Assert.False(File.Exists(settings));
        Assert.False(Directory.Exists(data));
        Assert.Equal("connect", context.Contents["main"].Actions![0].Id);

        await module.OnActionAsync("main", "connect", stop.Token);
        Assert.Equal("disconnect", context.Contents["main"].Actions![0].Id);
        // Kayıtlı komut, Claude Code'un çalıştırdığı gibi çalıştırılır.
        var stopping = RunHook(settings, "Stop", Hook("Stop", extra: new { last_assistant_message = "very private answer" }).Body);
        await Until(() => context.Contents.TryGetValue("detail", out var detail) && detail.LongText == "very private answer");
        await module.OnReplyAsync("detail", context.Contents["detail"].Reply!.Id, "peki ğüşıöç", stop.Token);
        var (code, output) = await stopping;
        Assert.Equal(2, code);
        Assert.EndsWith("peki ğüşıöç", output, StringComparison.Ordinal);
        Assert.Equal((0, ""), await RunHook(settings, "PostToolUse", Hook("PostToolUse", extra: new { tool_name = "Read" }).Body));
        Assert.DoesNotContain(context.Logs, l => l.Contains("private", StringComparison.Ordinal));

        await module.OnActionAsync("main", "disconnect", stop.Token);
        Assert.Equal("{}", File.ReadAllText(settings));
        Assert.False(File.Exists(Path.Combine(data, HookSettings.CallFile)));
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    [Fact]
    public async Task A_taken_port_is_reported_not_thrown()
    {
        var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        int port = ((IPEndPoint)taken.LocalEndpoint).Port;
        var context = new Context();
        await using var module = new ClaudeCodeModule(SettingsFile(), _folder, port, Waits, TimeProvider.System);
        using var stop = new CancellationTokenSource();
        TokenFile.Ensure(_folder);
        var running = module.StartAsync(context, stop.Token);
        await Until(() => context.Contents.ContainsKey("main"));
        Assert.Contains(port.ToString(System.Globalization.CultureInfo.InvariantCulture), context.Contents["main"].Text, StringComparison.Ordinal);
        Assert.False(running.IsFaulted);
        await stop.CancelAsync();
        taken.Stop();
    }

    private static string PluginFolder([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src/Plugins/Masthead.ClaudeCode"));

    [Fact]
    public void Manifest_settings_are_grouped_named_and_all_used()
    {
        string json = File.ReadAllText(Path.Combine(PluginFolder(), "plugin.json"));
        var manifest = PluginManifest.Parse(json, "claude-code");
        using var doc = JsonDocument.Parse(json);
        var settings = doc.RootElement.GetProperty("settings").EnumerateArray().ToArray();
        // Ada en çok 12 ayar okur.
        Assert.Equal(settings.Length, manifest.Settings.Count);
        var groups = doc.RootElement.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("id").GetString()).ToArray();
        Assert.All(settings, s => Assert.Contains(s.GetProperty("group").GetString(), groups));
        Assert.All(settings, s => Assert.True(s.GetProperty("note").GetString()!.Length <= 200 && s.GetProperty("notes").GetProperty("tr").GetString()!.Length <= 200));
        Assert.All(settings, s => Assert.True(s.GetProperty("name").GetString()!.Length <= 60 && s.GetProperty("names").GetProperty("tr").GetString()!.Length <= 60));
        string code = string.Concat(Directory.GetFiles(Path.Combine(PluginFolder(), "Data"), "*.cs").Select(File.ReadAllText));
        Assert.All(manifest.Settings, s => Assert.Contains($"\"{s.Id}\"", code, StringComparison.Ordinal));
    }
}
