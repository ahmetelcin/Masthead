using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Masthead.App.Platform;
using Masthead.Core.Calendar;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Microsoft.Win32;

namespace Masthead.App.Modules;

/// <summary>
/// Windows takvimi, kullanıcının bağladığı iCal takvimi ve giriş yaptıysa Google Takvim'i. İnternete yalnızca bağlantı
/// verildiyse veya giriş yapıldıysa çıkar. Yalnızca Google'a, yalnızca kullanıcı isteyince yazar; Masthead'in
/// eklemediği hiçbir etkinliği silmez. Yalnızca adaya eklenenler bu bilgisayarda durur.
/// </summary>
/// <param name="ownFile">Adadan eklenen etkinliklerin şifreli dosyası; <c>null</c> ise saklanmaz.</param>
/// <param name="openPage">Giriş yapılmamışken Google Takvim sayfasını tarayıcıda açar.</param>
internal sealed class CalendarModule(CalendarLink link, GoogleAccount google, string? ownFile, Action<Uri> openPage) : IIslandModule
{
    private static readonly TimeSpan Refresh = TimeSpan.FromMinutes(30), OpenRefresh = TimeSpan.FromMinutes(5), NoticeTime = TimeSpan.FromSeconds(10);
    /// <summary>Zamanlayıcı birkaç ms erken uyanabilir.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromMilliseconds(30);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 16 * 1024 * 1024 };
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly Lock _gate = new();
    private readonly WindowsCalendar _windows = new();
    private readonly HashSet<string> _told = [];
    private readonly OwnEvents _own = new(ownFile);
    private IIslandContext? _context;
    private IcalReader? _online;
    private Uri? _address;
    private CalendarEvent[] _read = [], _events = [];
    private DateOnly _selected = Today;
    private long _readAt;
    private TimeSpan _readAgain;
    private string? _problem;
    private GoogleEvent[] _google = [];
    /// <summary>Google'dan silinenler; iCal bağlantısı onları saatlerce daha verebilir.</summary>
    private readonly HashSet<(string, long, long)> _deleted = [];
    private DateOnly? _googleMonth;
    private long _googleAt;
    private TimeSpan _googleAgain;
    private int _notices, _attempt, _googleEdits;
    /// <summary>Art arda kaç kez ulaşılamadı.</summary>
    private int _failures, _googleFailures;
    private volatile bool _open;

    public string Id => CalendarContent.ModuleId;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("calendar-client/1.0");
        link.Changed += Wake;
        google.Changed += OnAccount;
        GameMode.Changed += Wake;
        SystemEvents.TimeChanged += OnTimeChanged;
        lock (_gate)
            Show();
        while (true)
        {
            // Bildirimler ve sayfa, yavaş bir bağlantıyı beklemesin.
            if (_online is null && link.Address is not null)
                await ReadEventsAsync();
            // Oyun sürerken ağa çıkılmaz; hatırlatmalar eldeki takvimle yine gelir. Kullanıcı adayı açtıysa beklenmez.
            if (MayDownload)
                await Task.WhenAll(DownloadAsync(ct), ReadGoogleAsync(ct));
            await ReadEventsAsync();
            await _wake.WaitAsync(NextWake(), ct);
        }
    }

    /// <summary>Yeni verilen bağlantı ve hesap oyun sırasında da hemen okunur.</summary>
    private bool MayDownload => _open || !GameMode.Quiet || link.Address != _address || google.SignedIn && _googleMonth is null;

    private async Task DownloadAsync(CancellationToken ct)
    {
        var address = link.Address;
        bool changed = address != _address;
        if (changed)
            (_address, _online) = (address, null);
        if (address is null || !changed && Stopwatch.GetElapsedTime(_readAt) < (_open && _readAgain > OpenRefresh ? OpenRefresh : _readAgain))
            return;
        string status;
        try
        {
            var online = IcalReader.Parse(Encoding.UTF8.GetString(await _http.GetByteArrayAsync(address, ct)));
            // Bozuk yanıt, eldeki takvimi silmesin.
            _online = online ?? _online;
            _failures = 0;
            (status, _readAgain) = (online is null ? Texts.Get("calendar.notCalendar") : Texts.Get("general.connected"), Refresh);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException)
        {
            var code = (e as HttpRequestException)?.StatusCode;
            bool refused = code is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.Gone;
            (status, _readAgain) = (refused ? Texts.Get("calendar.refused") : Texts.Get("calendar.unreachable"), refused ? Refresh : RetryRule.After(++_failures, Refresh));
            _context!.Log($"Couldn't read the calendar: {code?.ToString() ?? e.GetType().Name}"); // İleti adresi taşıyabilir, yazılmaz.
        }
        _readAt = Stopwatch.GetTimestamp();
        if (link.Address == address)
            link.Report(status);
    }

    private void OnAccount()
    {
        lock (_gate)
        {
            (_google, _googleMonth) = ([], null);
            _googleEdits++;
            Show();
        }
        Wake();
    }

    private async Task ReadGoogleAsync(CancellationToken ct)
    {
        while (google.SignedIn)
        {
            DateOnly shown;
            int edits;
            lock (_gate)
            {
                shown = new DateOnly(_selected.Year, _selected.Month, 1);
                edits = _googleEdits;
                if (shown == _googleMonth && Stopwatch.GetElapsedTime(_googleAt) < (_open && _googleAgain > OpenRefresh ? OpenRefresh : _googleAgain))
                    return;
            }
            string status;
            TimeSpan again;
            GoogleEvent[]? events = null;
            try
            {
                events = await FetchAsync(shown, ct);
                if (events is null)
                    return; // İzin kaldırılmış; hesap bunu söyledi.
                _googleFailures = 0;
                (status, again) = (Texts.Get("general.connected"), Refresh);
            }
            catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException or JsonException)
            {
                bool refused = (e as HttpRequestException)?.StatusCode == HttpStatusCode.Forbidden;
                (status, again) = (refused ? Texts.Get("google.refused") : Texts.Get("google.unreachable"), refused ? Refresh : RetryRule.After(++_googleFailures, Refresh));
                _context!.Log($"Couldn't read Google Calendar: {GoogleAccount.Reason(e)}");
            }
            lock (_gate)
            {
                // Okurken ekleme, silme veya çıkış yapıldıysa bu liste eskidir.
                if (edits != _googleEdits)
                    continue;
                (_google, _googleMonth, _googleAt, _googleAgain) = (events ?? _google, shown, Stopwatch.GetTimestamp(), again);
            }
            google.Report(status);
            return;
        }
    }

    /// <summary>Görünen ayın altı haftası ile bugün ve yarın.</summary>
    private async Task<GoogleEvent[]?> FetchAsync(DateOnly shown, CancellationToken ct)
    {
        var (first, today) = (CalendarContent.GridStart(shown), Today);
        bool covered = today >= first && today.AddDays(2) <= first.AddDays(CalendarContent.GridDays);
        var events = new List<GoogleEvent>();
        foreach (var (from, days) in covered ? [(first, CalendarContent.GridDays)] : new[] { (first, CalendarContent.GridDays), (today, 2) })
        {
            string? page = null;
            do
            {
                if (await google.SendAsync(HttpMethod.Get, GoogleCalendar.ListQuery(Midnight(from), Midnight(from.AddDays(days)), page), null, ct) is not { } answer)
                    return null;
                if (answer.Status != HttpStatusCode.OK)
                    throw new HttpRequestException(null, null, answer.Status);
                (var read, page) = GoogleCalendar.Read(answer.Text);
                events.AddRange(read);
            }
            while (page is not null);
        }
        return [.. events.DistinctBy(e => e.Event.Id)];
    }

    /// <summary>Google'a ekler. Ulaşılamazsa etkinlik adada kalır, yazılan kaybolmaz.</summary>
    private async Task AddToGoogleAsync(CalendarEvent added, CancellationToken ct)
    {
        string reason;
        try
        {
            var answer = await google.SendAsync(HttpMethod.Post, "", GoogleCalendar.AddBody(added, added.Id), ct);
            // 409: ilk istek ulaşmış, yanıtı kaybolmuş.
            if (answer?.Status is HttpStatusCode.OK or HttpStatusCode.Conflict)
            {
                lock (_gate)
                {
                    _google = [.. _google, new(GoogleCalendar.Added(added, added.Id), Ours: true)];
                    _googleEdits++;
                    _own.Remove(added.Id);
                    Show();
                }
                return;
            }
            reason = answer?.Status.ToString() ?? "not signed in";
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException or JsonException)
        {
            reason = GoogleAccount.Reason(e);
        }
        _context!.Log($"Couldn't add to Google: {reason}");
        ShowFailure(Texts.Get("google.notAdded"), Texts.Format("calendar.kept", ("name", added.Title)));
    }

    private async Task RemoveFromGoogleAsync(string googleId, CancellationToken ct)
    {
        GoogleEvent? removed;
        lock (_gate)
            removed = _google.FirstOrDefault(e => e.Ours && GoogleCalendar.GoogleId(e.Event.Id) == googleId);
        if (removed is null)
            return;
        string reason;
        try
        {
            var answer = await google.SendAsync(HttpMethod.Delete, $"/{Uri.EscapeDataString(googleId)}", null, ct);
            // 404 ve 410: Google'dan zaten silinmiş.
            if (answer?.Status is HttpStatusCode.NoContent or HttpStatusCode.OK or HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                lock (_gate)
                {
                    _google = [.. _google.Where(e => e.Event.Id != removed.Event.Id)];
                    _googleEdits++;
                    _deleted.Add(Same(removed.Event));
                    Show();
                }
                return;
            }
            reason = answer?.Status.ToString() ?? "not signed in";
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException or JsonException)
        {
            reason = GoogleAccount.Reason(e);
        }
        _context!.Log($"Couldn't delete from Google: {reason}");
        ShowFailure(Texts.Get("google.notDeleted"), removed.Event.Title);
    }

    /// <summary>Menü açıkken hap görünmez; sorun yazı kutusunda da yazar.</summary>
    private void ShowFailure(string title, string text)
    {
        lock (_gate)
        {
            (_problem, _attempt) = ($"{title}: {text}", _attempt + 1);
            Show();
            _context!.Notify(CalendarContent.Failed(title, text, ++_notices), NoticeTime);
        }
    }

    private static (string, long, long) Same(CalendarEvent e) => (e.Title, e.Start.UtcTicks, e.End.UtcTicks);

    private async Task ReadEventsAsync()
    {
        DateOnly shown;
        lock (_gate)
            shown = _selected;
        var today = Today;
        // Görünen ay ile bugün ve yarın: hatırlatma başka aya bakarken de gelsin.
        (DateOnly From, int Days)[] spans = [(CalendarContent.GridStart(shown), CalendarContent.GridDays), (today, 2)];
        var events = new List<CalendarEvent>();
        foreach (var (first, days) in spans)
        {
            var (from, to) = (Midnight(first), Midnight(first.AddDays(days)));
            events.AddRange(_online?.Between(from, to) ?? []);
            events.AddRange(await _windows.ReadAsync(from, to));
        }
        lock (_gate)
        {
            _read = [.. events];
            Show();
            var now = DateTimeOffset.Now;
            foreach (var soon in CalendarReminders.Due(_events, _told, now))
            {
                _told.Add(CalendarReminders.Key(soon));
                _context!.Notify(CalendarContent.Soon(soon, ++_notices, now), NoticeTime);
            }
        }
    }

    private static DateTimeOffset Midnight(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local));

    /// <summary>Kilit altında çağrılır.</summary>
    private void Show()
    {
        // Aynı etkinlik birkaç yerden gelebilir. Google'dan gelen önce: Masthead'in eklediği oradan silinebilir. Takvimden gelen,
        // adadakinden önce: adadan silinse de orada kalacağı için silme düğmesi olmaz.
        _events = [.. _google.Select(e => e.Event).Concat(_read.Where(e => !_deleted.Contains(Same(e)))).Concat(_own.All).DistinctBy(Same)];
        string empty = _events.Length > 0 || _online is not null || google.SignedIn && _googleMonth is not null ? Texts.Get("calendar.none")
            : google.SignedIn ? Texts.Get("google.reading")
            : link.Address is null ? Texts.Get("calendar.connectHint")
            : link.Status;
        var own = _own.All.Select(e => e.Id).Concat(_google.Where(e => e.Ours).Select(e => e.Event.Id)).ToHashSet(StringComparer.Ordinal);
        _context!.Publish(CalendarContent.Build(_events, _selected, _selected, DateTimeOffset.Now, empty, own, _attempt, _problem));
    }

    private TimeSpan NextWake()
    {
        var now = DateTimeOffset.Now;
        CalendarEvent[] events;
        lock (_gate)
            events = _events;
        TimeSpan?[] waits =
        [
            Refresh, // Windows takvimi de ara sıra okunur.
            google.SignedIn && MayDownload ? _googleAgain - Stopwatch.GetElapsedTime(_googleAt) : null,
            link.Address is null || !MayDownload ? null : _readAgain - Stopwatch.GetElapsedTime(_readAt),
            CalendarReminders.Next(events, now),
            // Başlayan etkinlik artık "sıradaki" değildir; gece yarısı "bugün" değişir.
            events.Where(e => !e.AllDay && e.Start > now).Select(e => (TimeSpan?)(e.Start - now)).Min(),
            Midnight(DateOnly.FromDateTime(now.DateTime).AddDays(1)) - now,
        ];
        var wait = waits.Min()!.Value;
        return (wait > TimeSpan.Zero ? wait : TimeSpan.Zero) + Late;
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        if (CalendarContent.Removed(actionId) is { } removed && GoogleCalendar.GoogleId(removed) is { } googleId)
            return RemoveFromGoogleAsync(googleId, ct);
        lock (_gate)
        {
            if (CalendarContent.Removed(actionId) is { } own)
            {
                if (!_own.Remove(own))
                    _context!.Log("Couldn't delete the event");
                Show();
                return Task.CompletedTask;
            }
            var (before, month) = (_selected, new DateOnly(_selected.Year, _selected.Month, 1));
            _selected = actionId switch
            {
                CalendarContent.PreviousAction => InMonth(month.AddMonths(-1)),
                CalendarContent.NextAction => InMonth(month.AddMonths(1)),
                CalendarContent.TodayAction => Today,
                _ => CalendarContent.Day(actionId) ?? _selected,
            };
            if (_selected == before)
                return Task.CompletedTask;
            Show();
            if ((before.Year, before.Month) != (_selected.Year, _selected.Month))
                Wake();
        }
        return Task.CompletedTask;
    }

    public async Task OnReplyAsync(string contentId, string replyId, string text, CancellationToken ct)
    {
        CalendarEvent? added;
        lock (_gate)
        {
            _problem = null;
            added = EventEntry.Parse(text, _selected, DateTime.Now, Guid.NewGuid().ToString("N"));
            if (added is null || !_own.Add(added))
            {
                if (added is not null)
                    _context!.Log("Couldn't save the event");
                (added, _attempt) = (null, _attempt + 1);
            }
            else
            {
                // Eklenen, başka bir gündeyse de hemen görünsün.
                _deleted.Remove(Same(added));
                (_selected, _attempt) = (DateOnly.FromDateTime(added.Start.LocalDateTime), 0);
            }
            Show();
        }
        if (added is not null && replyId == CalendarContent.GoogleReply)
        {
            if (google.SignedIn)
                await AddToGoogleAsync(added, ct);
            else
                openPage(EventEntry.GooglePage(added));
        }
        Wake();
    }

    /// <summary>Bu aya dönünce bugün, başka ayda ilk gün seçilir.</summary>
    private static DateOnly InMonth(DateOnly first) => (first.Year, first.Month) == (Today.Year, Today.Month) ? Today : first;

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        _open = open;
        if (_context is null)
            return Task.CompletedTask;
        lock (_gate)
        {
            // Kapanınca bugüne döner; bir dahaki açılışta eski bir gün görünmez.
            if (!open)
                (_selected, _problem, _attempt) = (Today, null, 0);
        }
        Wake();
        return Task.CompletedTask;
    }

    private void OnTimeChanged(object? sender, EventArgs e)
    {
        TimeZoneInfo.ClearCachedData();
        Wake();
    }

    private void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Zaten uyanmak üzere.
        }
    }

    public ValueTask DisposeAsync()
    {
        link.Changed -= Wake;
        google.Changed -= OnAccount;
        GameMode.Changed -= Wake;
        SystemEvents.TimeChanged -= OnTimeChanged;
        _http.Dispose();
        return ValueTask.CompletedTask;
    }
}
