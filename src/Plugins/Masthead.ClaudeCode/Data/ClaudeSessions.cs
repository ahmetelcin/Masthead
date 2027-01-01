using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Masthead.Core.Content;

namespace Masthead.ClaudeCode;

/// <summary>İsteğin adada ne kadar bekleyeceği. <see cref="ClickGuard"/>: yeni görünen izin bu süre dolmadan verilemez.</summary>
public sealed record ClaudeWaits(TimeSpan Request, TimeSpan Reply, TimeSpan ClickGuard)
{
    // Claude Code'un kendi süresinden biraz kısa: ada kararsız yanıtı kendisi versin.
    public static ClaudeWaits Default { get; } = new(TimeSpan.FromSeconds(HookSettings.RequestTimeout - 10),
        TimeSpan.FromSeconds(HookSettings.ReplyTimeout - 20), TimeSpan.FromMilliseconds(800));
}

public enum Connection { NotConnected, Connected, PortBusy, Invalid, Failed, Blocked }

/// <param name="Detail">Sayfanın yanındaki ikinci menü.</param>
public sealed record ClaudeView(IslandContent Main, IslandContent? Detail);

/// <summary>
/// Claude Code oturumları ve bekleyen istekleri. Karar yalnızca kullanıcının o isteğin düğmesine basmasıyla verilir;
/// süre dolması, bağlantının kopması, kapanış ve her hata "karar yok" demektir.
/// </summary>
public sealed class ClaudeSessions(Func<string, bool> isOn, ClaudeWaits waits, TimeProvider time)
{
    public const string MainId = "main", DetailId = "detail", ConnectAction = "connect", DisconnectAction = "disconnect";
    public const int MaxAnswer = ContentRules.MaxLongText;

    /// <summary>Claude Code, arada kullanıcı yazmadan en çok 8 kez uyandırılır; sonrakini sessizce atar.</summary>
    public const int MaxWakes = 8;
    private const int MaxSessions = ContentRules.MaxRows, MaxPending = 16, MaxQuestions = 4, MaxOptions = 4;
    private const string Glyph = "\uE8BD";

    private enum State { Working, Done, Needs }

    private sealed class Session(string id, string key, int number)
    {
        public string Id { get; } = id;
        public string Key { get; } = key;
        public int Number { get; } = number;
        public string? Folder;
        public State State;
        public string? Answer;
        public bool Unseen;
        public int Wakes, Process;
        public DateTimeOffset Seen;
    }

    private enum Kind { Permission, Question, Reply }

    private sealed record Question(string Text, bool Multi, IReadOnlyList<string> Options);

    private sealed class Pending(Kind kind, Session session)
    {
        public string Id { get; } = RandomNumberGenerator.GetHexString(12, lowercase: true);
        public Kind Kind { get; } = kind;
        public Session Session { get; } = session;
        public TaskCompletionSource<string?> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string Tool = "", Text = "";
        public string? Long;
        public bool Complete, Other;
        public JsonElement Input;
        public IReadOnlyList<Question> Questions = [];
        public Dictionary<string, string> Answers { get; } = new(StringComparer.Ordinal);
        public SortedSet<int> Chosen { get; } = [];
        public int Current => Answers.Count;
    }

    private readonly object _gate = new();
    private readonly List<Session> _sessions = [];
    private readonly List<Pending> _pending = [];
    private Session? _selected;
    private string? _shown;
    private DateTimeOffset _shownSince;
    private int _numbers;
    private bool _closed, _panel;

    public event Action? Changed;

    public event Action<IslandContent>? Notice;

    /// <returns>Claude Code'a verilecek yanıt; <c>null</c> ise karar yok.</returns>
    public Task<string?> HandleAsync(HookCall call, CancellationToken ct)
    {
        JsonElement hook;
        try
        {
            using var document = JsonDocument.Parse(call.Body);
            hook = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Task.FromResult<string?>(null);
        }
        if (hook.ValueKind != JsonValueKind.Object || Text(hook, "session_id") is not { Length: > 0 and <= 200 } id || Text(hook, "hook_event_name") is not { } name)
            return Task.FromResult<string?>(null);
        HashSet<int> others;
        lock (_gate)
            others = [.. _sessions.Where(s => s.Id != id && s.Process != 0).Select(s => s.Process)];
        if (ClaudeProcess.IsBackground(call, others))
            return Task.FromResult<string?>(null);

        Pending? pending = null;
        IslandContent? notice = null;
        lock (_gate)
        {
            if (_closed)
                return Task.FromResult<string?>(null);
            if (name == "SessionEnd")
            {
                if (_sessions.Find(s => s.Id == id) is { } ended)
                    Forget(ended);
            }
            else
            {
                var session = Touch(id, Text(hook, "cwd"), call.Process);
                string tool = Text(hook, "tool_name") ?? "";
                var input = hook.TryGetProperty("tool_input", out var value) ? value : default;
                switch (name)
                {
                    case "UserPromptSubmit":
                        Drop(p => p.Session == session);
                        (session.State, session.Unseen, session.Wakes) = (State.Working, false, 0);
                        break;
                    case "PostToolUse" or "PostToolUseFailure" or "PermissionDenied":
                        // Terminalden cevaplandı: aynı aracın aynı girdisi.
                        Drop(p => p.Session == session && p.Tool == tool && p.Kind != Kind.Reply
                            && (p.Kind == Kind.Question || JsonElement.DeepEquals(p.Input, input)));
                        (session.State, session.Unseen) = (State.Working, false);
                        break;
                    case "Stop":
                        (pending, notice) = Stopped(session, Text(hook, "last_assistant_message"));
                        break;
                    case "Notification":
                        notice = Notified(session, Text(hook, "notification_type"));
                        break;
                    case "PermissionRequest":
                        (pending, notice) = tool == "AskUserQuestion" ? Questioned(session, input) : Asked(session, tool, input);
                        break;
                }
            }
        }

        var result = pending is null ? Task.FromResult<string?>(null) : WaitAsync(pending, pending.Kind == Kind.Reply ? waits.Reply : waits.Request, ct);
        Changed?.Invoke();
        if (notice is not null)
            Notice?.Invoke(notice);
        return result;
    }

    private async Task<string?> WaitAsync(Pending pending, TimeSpan wait, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(wait);
        await using var registration = limit.Token.Register(() =>
        {
            bool resolved;
            lock (_gate)
            {
                resolved = Resolve(pending, null, unseen: true);
                // İstek Claude Code'un kendisinde cevaplandı; araç sürerken balon "?" ile kalmasın.
                if (resolved && ct.IsCancellationRequested && IsUrgent(pending))
                    (pending.Session.State, pending.Session.Unseen) = (State.Working, false);
            }
            if (resolved)
                Changed?.Invoke();
        });
        return await pending.Result.Task.ConfigureAwait(false);
    }

    /// <summary>Yalnızca kilit altında. Bir isteği tek bir taraf sonuçlandırır.</summary>
    private bool Resolve(Pending pending, string? response, bool unseen = false)
    {
        if (!_pending.Remove(pending))
            return false;
        var session = pending.Session;
        session.State = pending.Kind == Kind.Reply ? response is null ? State.Done : State.Working : response is null ? State.Needs : State.Working;
        // Cevap beklemek bitince, çoktan görülen yanıt yeniden "görülmedi" olmasın.
        session.Unseen = response is null && unseen && (IsUrgent(pending) || session.Unseen);
        // Sırada başka istek varsa o öne gelsin.
        if (_pending.Any(IsUrgent))
            _selected = null;
        pending.Result.TrySetResult(response);
        return true;
    }

    private void Drop(Predicate<Pending> which)
    {
        foreach (var pending in _pending.FindAll(which))
            Resolve(pending, null);
    }

    private void Forget(Session session)
    {
        Drop(p => p.Session == session);
        _sessions.Remove(session);
        if (_selected == session)
            _selected = null;
    }

    /// <summary>Claude'un işini durduran istek; bitmiş yanıta cevap yazmak acele değildir.</summary>
    private static bool IsUrgent(Pending pending) => pending.Kind != Kind.Reply;

    /// <summary>Süreci haber vermeden kapanan oturumları unutur; yoksa cevap kutusu boşa yazdırır.</summary>
    public void ForgetClosed(Func<int, bool> isRunning)
    {
        lock (_gate)
        {
            foreach (var session in _sessions.FindAll(s => s.Process != 0 && !isRunning(s.Process)))
                Forget(session);
        }
    }

    private Session Touch(string id, string? cwd, int process)
    {
        var session = _sessions.Find(s => s.Id == id);
        if (session is null)
        {
            if (_sessions.Count >= MaxSessions && _sessions.Where(s => !_pending.Any(p => p.Session == s && IsUrgent(p))).MinBy(s => s.Seen) is { } oldest)
                Forget(oldest);
            ++_numbers;
            _sessions.Add(session = new(id, $"s{_numbers.ToString(CultureInfo.InvariantCulture)}", _numbers));
        }
        session.Seen = time.GetUtcNow();
        if (process != 0)
            session.Process = process;
        // Yol Windows'ta da Linux'ta da aynı okunur.
        if (cwd?.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries) is [.., var folder])
            session.Folder = folder;
        return session;
    }

    private void Add(Pending pending)
    {
        // Kullanıcı açık adada bir oturuma cevap verirken ekran altından değişmesin; öteki istek listede görünür.
        var current = Current();
        bool busy = current is not null && _pending.Any(p => p.Session == current && (_panel || IsUrgent(p)));
        if (IsUrgent(pending) && !busy)
            _selected = null;
        else if (_panel)
            _selected ??= current;
        _pending.Add(pending);
        pending.Session.State = pending.Kind == Kind.Reply ? State.Done : State.Needs;
    }

    private (Pending?, IslandContent?) Stopped(Session session, string? answer)
    {
        Drop(p => p.Session == session);
        (session.Answer, session.State, session.Unseen) = (answer is null ? null : Short(answer, MaxAnswer), State.Done, true);

        Pending? pending = null;
        if (isOn("reply") && session.Wakes < MaxWakes && _pending.Count < MaxPending)
            Add(pending = new Pending(Kind.Reply, session));
        return (pending, isOn("answer-notice") ? Note(session, Texts.Get("notice.done"), Preview(session), asking: false) : null);
    }

    private IslandContent? Notified(Session session, string? type)
    {
        if (type == "idle_prompt")
        {
            // Bitişi zaten haber verildiyse, görülen yanıt için balon geri gelmesin.
            (session.State, session.Unseen) = (State.Done, session.Unseen || session.State != State.Done);
            return isOn("idle-notice") ? Note(session, Texts.Get("notice.idle"), null, asking: false) : null;
        }
        if (type is not ("permission_prompt" or "elicitation_dialog" or "agent_needs_input") || _pending.Any(p => p.Session == session && IsUrgent(p)))
            return null;
        (session.State, session.Unseen) = (State.Needs, true);
        return isOn("request-notice") ? Note(session, Texts.Get("notice.needs"), null, asking: true) : null;
    }

    private (Pending?, IslandContent?) Asked(Session session, string tool, JsonElement input)
    {
        // Plan onayı adadan verilmez.
        if (!isOn("permissions") || tool is "" or "ExitPlanMode" || _pending.Count >= MaxPending)
            return default;
        Drop(p => p.Session == session && p.Kind == Kind.Reply);
        var (text, complete, whole) = Readable.Tool(tool, input);
        string shortTool = Short(Readable.OneLine(tool), 60);
        var pending = new Pending(Kind.Permission, session)
        {
            Tool = tool,
            Input = input,
            Complete = complete,
            Text = complete ? text : whole is null ? Texts.Format("permission.hidden", ("tool", shortTool)) : Texts.Format("permission.long", ("tool", shortTool)),
            Long = complete ? null : whole,
        };
        Add(pending);
        return (pending, isOn("request-notice") ? Note(session, Texts.Get("notice.permission"), shortTool, asking: true) : null);
    }

    private (Pending?, IslandContent?) Questioned(Session session, JsonElement input)
    {
        if (!isOn("questions") || _pending.Count >= MaxPending || Questions(input) is not { } questions)
            return default;
        Drop(p => p.Session == session && p.Kind == Kind.Reply);
        var pending = new Pending(Kind.Question, session) { Tool = "AskUserQuestion", Input = input, Questions = questions };
        Add(pending);
        return (pending, isOn("request-notice") ? Note(session, Texts.Get("notice.question"), Short(questions[0].Text, 120), asking: true) : null);
    }

    /// <returns>Adada eksiksiz gösterilemeyecek soru varsa <c>null</c>; Claude Code kendi sorar.</returns>
    private static List<Question>? Questions(JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object || !input.TryGetProperty("questions", out var list) || list.ValueKind != JsonValueKind.Array
            || list.GetArrayLength() is 0 or > MaxQuestions)
            return null;
        List<Question> questions = [];
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || Text(item, "question") is not { Length: > 0 } text
                || !item.TryGetProperty("options", out var options) || options.ValueKind != JsonValueKind.Array || options.GetArrayLength() is 0 or > MaxOptions)
                return null;
            string[] labels = [.. options.EnumerateArray().Select(o => o.ValueKind == JsonValueKind.Object ? Text(o, "label") ?? "" : "")];
            if (labels.Any(string.IsNullOrWhiteSpace))
                return null;
            var question = new Question(text, item.TryGetProperty("multiSelect", out var multi) && multi.ValueKind == JsonValueKind.True, labels);
            // Cevaplar soru metniyle eşlenir.
            if (!Readable.Fits(Shown(question)) || questions.Any(q => q.Text == text))
                return null;
            questions.Add(question);
        }
        return questions;
    }

    /// <summary>Düğmeye sığmayan seçenekler metinde numarayla yazılır.</summary>
    private static bool Numbered(Question question) => question.Options.Any(o => o.Length > ContentRules.MaxLabel)
        || question.Options.Distinct(StringComparer.Ordinal).Count() != question.Options.Count;

    private static string Shown(Question question) => Readable.OneLine(Numbered(question)
        ? $"{question.Text} {string.Join("  ", question.Options.Select((o, i) => $"{(i + 1).ToString(CultureInfo.InvariantCulture)}) {o}"))}"
        : question.Text);

    /// <summary>Kullanıcı bir düğmeye bastı.</summary>
    public void Action(string actionId)
    {
        string[] parts = actionId.Split(':');
        if (parts.Length < 2)
            return;
        lock (_gate)
        {
            if (parts[0] == "select")
                _selected = _sessions.Find(s => s.Key == parts[1]) ?? _selected;
            else if (_pending.Find(p => p.Id == parts[1]) is { } pending)
                Act(pending, parts);
        }
        Changed?.Invoke();
    }

    private void Act(Pending pending, string[] parts)
    {
        switch (parts[0])
        {
            case "allow" when pending.Kind == Kind.Permission && pending.Complete:
                if (!isOn("permissions"))
                    Resolve(pending, null);
                // Ekranda az önce beliren düğmeye yoldaki bir tıklama izin vermesin.
                else if (_shown == pending.Id && time.GetUtcNow() - _shownSince >= waits.ClickGuard)
                    Resolve(pending, Decision(new { behavior = "allow" }));
                break;
            case "deny" when pending.Kind == Kind.Permission:
                Resolve(pending, Decision(new { behavior = "deny", message = "Denied by the user in Masthead." }));
                break;
            case "skip" when IsUrgent(pending):
                Resolve(pending, null);
                break;
            case "other" or "back" when pending.Kind == Kind.Question:
                pending.Other = parts[0] == "other";
                break;
            // Soru numarası eskiyse tıklama bir önceki soruya aittir.
            case "opt" when pending.Kind == Kind.Question && parts.Length == 4 && Number(parts[2]) == pending.Current && Number(parts[3]) is { } option:
                var question = pending.Questions[pending.Current];
                if (option >= question.Options.Count)
                    break;
                if (!question.Multi)
                    Answer(pending, question.Options[option]);
                else if (!pending.Chosen.Remove(option))
                    pending.Chosen.Add(option);
                break;
            case "send" when pending.Kind == Kind.Question && parts.Length == 3 && Number(parts[2]) == pending.Current && pending.Chosen.Count > 0:
                Answer(pending, string.Join(",", pending.Chosen.Select(i => pending.Questions[pending.Current].Options[i])));
                break;
        }
    }

    /// <summary>Kullanıcı yazı kutusundan gönderdi.</summary>
    public void Reply(string replyId, string text)
    {
        string[] parts = replyId.Split(':');
        text = text.Trim();
        if (parts.Length < 2 || text.Length == 0)
            return;
        IslandContent? notice = null;
        lock (_gate)
        {
            if (parts[0] == "r")
            {
                // Kutu oturuma aittir: kullanıcı yazarken yeni yanıt gelirse yazdığı yine aynı oturuma gider.
                if (_pending.Find(p => p.Kind == Kind.Reply && p.Session.Key == parts[1]) is { } waiting)
                {
                    waiting.Session.Wakes++;
                    Resolve(waiting, $"The user replied from Masthead. Treat this as their next message:\n{text}");
                }
                else
                {
                    notice = new IslandContent(MainId, Texts.Get("notice.notSent"), Short(text, 120), new IslandIcon(Glyph));
                }
            }
            else if (parts[0] == "q" && parts.Length == 3 && _pending.Find(p => p.Id == parts[1]) is { Kind: Kind.Question } pending
                && Number(parts[2]) == pending.Current)
            {
                Answer(pending, text);
            }
        }
        Changed?.Invoke();
        if (notice is not null)
            Notice?.Invoke(notice);
    }

    private void Answer(Pending pending, string answer)
    {
        pending.Answers[pending.Questions[pending.Current].Text] = answer;
        pending.Chosen.Clear();
        pending.Other = false;
        if (pending.Current < pending.Questions.Count)
            return;
        var input = pending.Input.EnumerateObject().Where(p => p.Name != "answers").ToDictionary(p => p.Name, p => (object)p.Value, StringComparer.Ordinal);
        input["answers"] = pending.Answers;
        Resolve(pending, Decision(new { behavior = "allow", updatedInput = input }));
    }

    private static string Decision(object decision) => JsonSerializer.Serialize(new { hookSpecificOutput = new { hookEventName = "PermissionRequest", decision } });

    /// <summary>Panel kapanınca bitmiş yanıtlar görülmüş sayılır ve seçim bırakılır.</summary>
    public void PanelOpen(bool open)
    {
        lock (_gate)
        {
            if (_panel && !open)
            {
                foreach (var session in _sessions)
                    session.Unseen = false;
                _selected = null;
            }
            else if (open)
            {
                _selected ??= Current();
            }
            _panel = open;
        }
        Changed?.Invoke();
    }

    /// <summary>Bekleyen her şeyi karar vermeden kapatır ve oturumları unutur.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            Drop(_ => true);
            _sessions.Clear();
            _selected = null;
        }
        Changed?.Invoke();
    }

    public void Close()
    {
        lock (_gate)
            _closed = true;
        Clear();
    }

    private Session? Current() => _selected ?? _pending.Find(IsUrgent)?.Session ?? _sessions.MaxBy(s => s.Seen);

    public ClaudeView View(Connection connection, int port = 0)
    {
        lock (_gate)
        {
            bool mascot = isOn("mascot");
            var current = Current();
            bool Waits(Session s) => s.Unseen || _pending.Any(p => p.Session == s && IsUrgent(p));
            bool waiting = mascot && _sessions.Any(Waits);
            bool asking = _sessions.Any(s => s.State == State.Needs && Waits(s));
            var icon = waiting ? new IslandIcon(Png: Mascot.Png(asking)) : new IslandIcon(Glyph);

            IslandRow[] rows = [.. _sessions.Where(s => isOn("sessions") || s == current).Select(s => new IslandRow(s.Key, Name(s),
                s.State == State.Working ? Texts.Get("state.working") : s.State == State.Needs ? Texts.Get("state.needs") : Texts.Get("state.done"),
                Icon: mascot && Waits(s) ? new IslandIcon(Png: Mascot.Png(s.State == State.Needs)) : new IslandIcon(Glyph),
                Note: Preview(s), Action: $"select:{s.Key}"))];

            string? status = connection switch
            {
                Connection.NotConnected => Texts.Get("status.notConnected"),
                Connection.PortBusy => Texts.Format("status.port", ("port", port.ToString(CultureInfo.InvariantCulture))),
                Connection.Invalid => Texts.Get("status.invalid"),
                Connection.Failed => Texts.Get("status.failed"),
                Connection.Blocked => Texts.Get("status.blocked"),
                _ => rows.Length == 0 ? Texts.Get("status.ready") : null,
            };
            var button = connection is Connection.Connected or Connection.Blocked
                ? new IslandAction(DisconnectAction, Texts.Get("action.disconnect"))
                : new IslandAction(ConnectAction, Texts.Get("action.connect"));
            var main = new IslandContent(MainId, waiting ? Texts.Get("title.waiting") : "Claude Code", status, icon,
                Actions: [button], PanelOnly: true, Rows: rows.Length == 0 ? null : rows,
                Layout: rows.Length == 0 ? IslandLayout.Auto : IslandLayout.Inbox) { Badge = waiting ? icon : null, Setup = rows.Length == 0 && connection is not (Connection.Connected or Connection.Blocked) };

            return new ClaudeView(main, current is null ? null : Detail(current));
        }
    }

    private IslandContent? Detail(Session session)
    {
        var pending = _pending.Find(p => p.Session == session);
        if (pending?.Id != _shown)
            (_shown, _shownSince) = (pending?.Id, time.GetUtcNow());

        IslandContent Content(string title, string? text, List<IslandAction>? actions = null, IslandReply? reply = null, string? longText = null) =>
            new(DetailId, title, text, Actions: actions, PanelOnly: true, Layout: IslandLayout.Detail,
                CompanionOf: new("claude-code", MainId), Reply: reply, OfRow: session.Key) { LongText = longText };

        string name = Name(session);
        if (pending is { Kind: Kind.Permission })
        {
            List<IslandAction> actions = [];
            if (pending.Complete && isOn("permissions"))
                actions.Add(new($"allow:{pending.Id}", Texts.Get("action.allow"), new IslandIcon("\uE73E")));
            actions.Add(new($"deny:{pending.Id}", Texts.Get("action.deny"), new IslandIcon("\uE711")));
            actions.Add(new($"skip:{pending.Id}", Texts.Get("action.inClaude")));
            return Content(Texts.Format("title.permission", ("name", name)), pending.Text, actions, longText: pending.Long);
        }
        if (pending is { Kind: Kind.Question })
        {
            var question = pending.Questions[pending.Current];
            string at = pending.Current.ToString(CultureInfo.InvariantCulture);
            var skip = new IslandAction($"skip:{pending.Id}", Texts.Get("action.inClaude"), new IslandIcon("\uE8A7"), IconOnly: true);
            string title = Texts.Format("title.question", ("name", name));
            if (pending.Other)
                return Content(title, Shown(question), [new($"back:{pending.Id}", Texts.Get("action.back"), new IslandIcon("\uE72B"), IconOnly: true), skip],
                    new($"q:{pending.Id}:{at}", Texts.Get("reply.answer")));
            bool numbered = Numbered(question);
            List<IslandAction> actions = [.. question.Options.Select((o, i) => new IslandAction($"opt:{pending.Id}:{at}:{i.ToString(CultureInfo.InvariantCulture)}",
                numbered ? (i + 1).ToString(CultureInfo.InvariantCulture) : o, Selected: pending.Chosen.Contains(i)))];
            if (question.Multi)
                actions.Add(new($"send:{pending.Id}:{at}", Texts.Get("action.send"), new IslandIcon("\uE724"), IconOnly: true));
            actions.Add(new($"other:{pending.Id}", Texts.Get("action.other"), new IslandIcon("\uE70F"), IconOnly: true));
            actions.Add(skip);
            return Content(title, Shown(question), actions);
        }

        string? answer = isOn("answer") && !string.IsNullOrWhiteSpace(session.Answer) ? session.Answer : null;
        var reply = pending is null ? null : new IslandReply($"r:{session.Key}", Texts.Get("reply.next"));
        if (answer is not null)
            return Content(name, null, reply: reply, longText: answer);
        return reply is not null ? Content(name, Texts.Get("state.done"), reply: reply)
            : session.State == State.Needs ? Content(name, Texts.Get("notice.needs")) : null;
    }

    private string Name(Session session) => isOn("folder") && session.Folder is { } folder
        ? Short(folder, ContentRules.MaxLabel)
        : Texts.Format("session.name", ("number", session.Number.ToString(CultureInfo.InvariantCulture)));

    private string? Preview(Session session) => isOn("answer") && session.Answer is { } answer && !string.IsNullOrWhiteSpace(answer)
        ? Short(answer.ReplaceLineEndings(" ").Trim(), ContentRules.MaxRowText)
        : null;

    private IslandContent Note(Session session, string title, string? text, bool asking) => new(MainId, title,
        text is null ? Name(session) : $"{Name(session)} · {text}",
        isOn("mascot") ? new IslandIcon(Png: Mascot.Png(asking)) : new IslandIcon(Glyph));

    private static string Short(string text, int max)
    {
        if (text.Length <= max)
            return text;
        int cut = max - 1;
        if (char.IsHighSurrogate(text[cut - 1]))
            cut--;
        return text[..cut] + "…";
    }

    private static int? Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : null;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
