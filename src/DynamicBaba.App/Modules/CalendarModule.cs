using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Calendar;
using DynamicBaba.Core.Modules;
using Microsoft.Win32;

namespace DynamicBaba.App.Modules;

/// <summary>
/// Windows takvimi ve kullanıcının bağladığı iCal takvimi. Onlara hiçbir şey yazmaz; internete yalnızca bağlantı
/// verildiyse, yalnızca o adrese çıkar. Kullanıcının adadan ekledikleri bu bilgisayarda durur.
/// </summary>
/// <param name="ownFile">Adadan eklenen etkinliklerin şifreli dosyası; <c>null</c> ise saklanmaz.</param>
/// <param name="openPage">Google Takvim sayfasını tarayıcıda açar.</param>
internal sealed class CalendarModule(CalendarLink link, string? ownFile, Action<Uri> openPage) : IIslandModule
{
    private static readonly TimeSpan Refresh = TimeSpan.FromMinutes(30), OpenRefresh = TimeSpan.FromMinutes(5), Retry = TimeSpan.FromMinutes(1), NoticeTime = TimeSpan.FromSeconds(10);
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
    private int _notices, _attempt;
    private volatile bool _open;

    public string Id => CalendarContent.ModuleId;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("calendar-client/1.0");
        link.Changed += Wake;
        SystemEvents.TimeChanged += OnTimeChanged;
        lock (_gate)
            Show();
        while (true)
        {
            // Bildirimler ve sayfa, yavaş bir bağlantıyı beklemesin.
            if (_online is null && link.Address is not null)
                await ReadEventsAsync();
            await DownloadAsync(ct);
            await ReadEventsAsync();
            await _wake.WaitAsync(NextWake(), ct);
        }
    }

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
            (status, _readAgain) = (online is null ? "Bağlantı bir takvim vermiyor. iCal biçimindeki gizli adresi yapıştırdığından emin ol." : "Bağlı", Refresh);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException)
        {
            var code = (e as HttpRequestException)?.StatusCode;
            bool refused = code is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.Gone;
            (status, _readAgain) = (refused ? "Takvim bu bağlantıyı kabul etmiyor; adresi yenilenmiş olabilir." : "Takvime şu an ulaşılamıyor, yeniden denenecek.", refused ? Refresh : Retry);
            _context!.Log($"Takvim okunamadı: {code?.ToString() ?? e.GetType().Name}"); // İleti adresi taşıyabilir, yazılmaz.
        }
        _readAt = Stopwatch.GetTimestamp();
        if (link.Address == address)
            link.Report(status);
    }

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
        // Aynı etkinlik birkaç yerden gelebilir. Takvimden gelen önce: adadan silinse de orada kalacağı için silme düğmesi olmaz.
        _events = [.. _read.Concat(_own.All).DistinctBy(e => (e.Title, e.Start.UtcTicks, e.End.UtcTicks))];
        string empty = _events.Length > 0 || _online is not null ? "Etkinlik yok"
            : link.Address is null ? "Etkinlik yok. Google Takvim'i Ayarlar › Genel'den bağlayabilirsin."
            : link.Status;
        _context!.Publish(CalendarContent.Build(_events, _selected, _selected, DateTimeOffset.Now, empty, _own.All.Select(e => e.Id).ToHashSet(StringComparer.Ordinal), _attempt));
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
            link.Address is null ? null : _readAgain - Stopwatch.GetElapsedTime(_readAt),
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
        lock (_gate)
        {
            if (CalendarContent.Removed(actionId) is { } removed)
            {
                if (!_own.Remove(removed))
                    _context!.Log("Etkinlik silinemedi");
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

    public Task OnReplyAsync(string contentId, string replyId, string text, CancellationToken ct)
    {
        CalendarEvent? added;
        lock (_gate)
        {
            added = EventEntry.Parse(text, _selected, DateTime.Now, Guid.NewGuid().ToString("N"));
            if (added is null || !_own.Add(added))
            {
                if (added is not null)
                    _context!.Log("Etkinlik saklanamadı");
                (added, _attempt) = (null, _attempt + 1);
            }
            else
            {
                // Eklenen, başka bir gündeyse de hemen görünsün.
                (_selected, _attempt) = (DateOnly.FromDateTime(added.Start.LocalDateTime), 0);
            }
            Show();
        }
        if (added is not null && replyId == CalendarContent.GoogleReply)
            openPage(EventEntry.GooglePage(added));
        Wake();
        return Task.CompletedTask;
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
                _selected = Today;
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
        SystemEvents.TimeChanged -= OnTimeChanged;
        _http.Dispose();
        return ValueTask.CompletedTask;
    }
}
