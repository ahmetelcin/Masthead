using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using Masthead.App.Platform;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.Modules;
using Masthead.Core.Notifications;

namespace Masthead.App.Modules;

/// <summary>Windows bildirimleri: geleni hapta, hepsini sayfada gösterir. Metinler yalnızca bellekte durur.</summary>
/// <param name="onlyApp">Deneme kipinde yalnızca bu uygulamanın bildirimleri.</param>
public sealed class NotificationModule(NoticeOptions options, string? onlyApp = null) : IIslandModule
{
    public const string ModuleId = "notices";

    private static readonly TimeSpan Watch = TimeSpan.FromMilliseconds(250), Poll = TimeSpan.FromSeconds(2), GameWatch = TimeSpan.FromSeconds(1), AccessRetry = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan QuietSample = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan NoticeTime = TimeSpan.FromSeconds(5);
    private static readonly ContentKey InboxKey = new(ModuleId, NoticeContent.InboxId);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly NoticeInbox _inbox = new();
    private NotificationReader? _reader;
    private IIslandContext? _context;
    private uint? _peeked, _copied;
    private string? _error;
    private bool _ringing;
    private long? _rangAt;
    private bool _quietBefore, _quietNow;
    private long _quietAt;
    private IReadOnlyList<RecentToast> _recent = [];
    private IReadOnlySet<uint> _readable = new HashSet<uint>();

    public string Id => ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        _reader = new NotificationReader();
        while (!await _reader.RequestAccessAsync())
        {
            context.Publish(new IslandContent(NoticeContent.InboxId, Texts.Get("page.notifications"), Texts.Get("notice.noAccess"),
                new IslandIcon("\uEA8F"), PanelOnly: true) { Setup = true });
            await Task.Delay(AccessRetry, ct);
        }
        if (!_reader.CanWatch)
            context.Log("Couldn't open the notification database; the list will be read periodically and app buttons won't show");

        options.Changed += OnOptions;
        WindowsBanner.Reopen();
        WindowsTones.Reopen();
        try
        {
            using var timer = new PeriodicTimer(_reader.CanWatch ? Watch : Poll);
            bool again = true;
            do
            {
                if (_reader.CanWatch && GameMode.Slower(Watch, GameWatch) is var period && timer.Period != period)
                    timer.Period = period;
                SampleQuiet();
                // Bildirimin sesli olup olmadığı ancak veritabanından bilinir; o yoksa Windows'un sesi kalır.
                _ringing = WindowsTones.Set(silent: _reader.CanWatch && options.Settings.Tone is not null);
                // Veritabanı dinleyiciden biraz önce değişebilir; bir sonraki turda bir kez daha okunur.
                bool changed = _reader.Changed();
                if (changed || again)
                    await RefreshAsync(ct);
                again = changed;
                // Okunamayan durumda aramalar da fark edilmez; o zaman balonlar yerinde kalır.
                WindowsBanner.Set(hidden: _reader.CanWatch && options.Settings.HideBanners && !options.IslandHidden && !BannerRule.Needed(_recent, _readable, DateTimeOffset.Now));
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        finally
        {
            options.Changed -= OnOptions;
        }
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            _recent = _reader!.Recent(BannerRule.Lifetime);
            var notices = await _reader.ReadAsync();
            _readable = notices.Select(n => n.Id).ToHashSet();
            if (onlyApp is not null)
                notices = [.. notices.Where(n => n.App.Id == onlyApp)];
            options.Saw(notices.Select(n => n.App));
            var settings = options.Settings;
            var fresh = _inbox.Update(notices, settings, DateTimeOffset.Now);
            foreach (string gone in _inbox.TakeGone())
                Withdraw(gone);
            // Rahatsız etmeyin açıkken gelenler yalnızca sayfada birikir.
            bool quiet = fresh.Count > 0 && IsQuiet();
            if (!quiet && _ringing && settings.Tone is { } tone && NoticeTone.Rings(fresh, _rangAt is { } at ? Stopwatch.GetElapsedTime(at) : null))
            {
                _rangAt = Stopwatch.GetTimestamp();
                TonePlayer.Play(tone, settings.Volume);
            }
            foreach (var burst in quiet ? [] : fresh.Reverse())
            {
                if (NoticeContent.Buttons(burst, new(ModuleId, burst.ContentId), settings) is { } buttons)
                    _context!.Publish(buttons);
                else
                    _context!.Remove(NoticeContent.ButtonsId(burst.ContentId));
                _context!.Notify(NoticeContent.Pill(burst, settings), NoticeTime, dropWhenHidden: true);
            }
            Show();
            _error = null;
        }
        catch (Exception e) when (e is COMException or TimeoutException)
        {
            // Bildirim hizmeti yeniden başlıyor olabilir. Aynı hata günlüğü doldurmasın.
            if (_error != e.Message)
                _context!.Log($"Couldn't read notifications: {e.Message}");
            _error = e.Message;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Windows oyun başlayınca "Rahatsız etmeyin"i kendiliğinden açar. Kullanıcı bildirimleri oyunda da istediyse
    /// yalnızca oyundan önce de açık olan, yani kendi açtığı sayılır.
    /// </summary>
    private bool IsQuiet() => DoNotDisturb.IsOn && !(GameMode.Active && options.ShowsInGames && !_quietBefore);

    /// <summary>Oyun algılanmadan az önce kendiliğinden açılmış olabilir; bu yüzden bir önceki örnek kullanılır.</summary>
    private void SampleQuiet()
    {
        if (GameMode.Active || Stopwatch.GetElapsedTime(_quietAt) < QuietSample)
            return;
        (_quietBefore, _quietNow, _quietAt) = (_quietNow, DoNotDisturb.IsOn, Stopwatch.GetTimestamp());
    }

    /// <summary>Sayfayı ve ikinci menüyü eldeki listeyle çizer.</summary>
    private void Show()
    {
        var (settings, now) = (options.Settings, DateTimeOffset.Now);
        var visible = _inbox.Visible(settings);
        if (NoticeContent.Inbox(visible, settings, now) is { } inbox)
            _context!.Publish(inbox);
        else
            _context!.Remove(NoticeContent.InboxId);
        if (visible.FirstOrDefault(n => n.Id == _peeked) is { } notice)
            _context.Publish(NoticeContent.Detail(notice, InboxKey, settings, _inbox.IsMuted(notice.App.Id, now), notice.Id == _copied));
        else
            _context.Remove(NoticeContent.DetailId);
    }

    private void Withdraw(string contentId)
    {
        _context!.Remove(contentId);
        _context.Remove(NoticeContent.ButtonsId(contentId));
    }

    private void OnOptions() => _ = Task.Run(async () =>
    {
        await _gate.WaitAsync();
        try
        {
            Show();
        }
        finally
        {
            _gate.Release();
        }
    });

    public async Task OnPanelAsync(bool open, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_reader is null || _inbox.All.Count == 0)
                return;
            // Açılınca "5 dk" gibi süreler yenilenir, kapanınca ikinci menü unutulur.
            _peeked = _copied = null;
            Show();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (contentId == NoticeContent.InboxId)
            {
                if (NoticeContent.Peeked(actionId) is { } peeked)
                {
                    _peeked = peeked;
                    _copied = null;
                    Show();
                }
                else if (NoticeContent.Opened(actionId) is { } opened && Find(opened) is { } row)
                    Open(row, [row]);
                else if (actionId == NoticeContent.ClearAction)
                    Remove(_inbox.Visible(options.Settings));
                return;
            }
            string pill = NoticeContent.NoticeOf(contentId);
            if (contentId == NoticeContent.DetailId)
            {
                if (_peeked is { } id && Find(id) is { } notice)
                    Act(notice, [notice], actionId);
            }
            else if (_inbox.Burst(pill) is { } burst)
            {
                Act(burst.Latest, burst.Notices, actionId);
                Withdraw(pill); // İşi bitti; sayfada duruyorsa orada kalır.
            }
        }
        catch (Exception e) when (e is COMException or Win32Exception)
        {
            _context!.Log($"Notification action failed: 0x{e.HResult:X}");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task OnReplyAsync(string contentId, string replyId, string text, CancellationToken ct)
    {
        if (NoticeContent.Replied(replyId) is not { } id)
            return;
        await _gate.WaitAsync(ct);
        try
        {
            bool sent = false;
            try
            {
                sent = _reader!.Reply(id, text);
            }
            catch (COMException e)
            {
                _context!.Log($"Couldn't deliver the reply: 0x{e.HResult:X}");
            }
            if (!sent)
            {
                _context!.Notify(new IslandContent("unsent", Texts.Get("notice.unsent"), Texts.Get("notice.unsentText"), new IslandIcon("\uE783")), NoticeTime);
                return;
            }
            _reader!.Remove(id);
            // Yazarken aynı uygulamadan yenisi geldiyse o görünmeli.
            string pill = NoticeContent.NoticeOf(contentId);
            if (_inbox.Burst(pill)?.Latest.Id == id)
                Withdraw(pill);
        }
        finally
        {
            _gate.Release();
        }
    }

    private AppNotice? Find(uint id) => _inbox.All.FirstOrDefault(n => n.Id == id);

    private void Act(AppNotice notice, IReadOnlyList<AppNotice> all, string actionId)
    {
        switch (actionId)
        {
            case NoticeContent.OpenAction:
                Open(notice, all);
                break;
            case NoticeContent.CopyAction:
                if (Copy(NoticeContent.Copied(notice), NoticeContent.CopiesCode(notice)))
                    _copied = notice.Id;
                Show();
                break;
            case NoticeContent.MuteAction:
                _inbox.ToggleMute(notice.App.Id, DateTimeOffset.Now);
                Show();
                break;
            case NoticeContent.DismissAction:
                Remove(all);
                break;
            case var _ when NoticeContent.Button(actionId) is { } button:
                _reader!.Press(notice.Id, button);
                Remove([notice]);
                break;
        }
    }

    private void Open(AppNotice notice, IReadOnlyList<AppNotice> all)
    {
        _reader!.Open(notice.Id);
        Remove(all);
    }

    /// <summary>Liste, veritabanı değişince kendiliğinden yenilenir.</summary>
    private void Remove(IEnumerable<AppNotice> notices)
    {
        foreach (var notice in notices)
            _reader!.Remove(notice.Id);
    }

    private bool Copy(string text, bool secret) => Application.Current.Dispatcher.Invoke(() =>
    {
        try
        {
            var data = new DataObject(DataFormats.UnicodeText, text);
            if (secret)
                ClipboardWatch.MarkPrivate(data);
            Clipboard.SetDataObject(data, copy: true);
            return true;
        }
        catch (COMException e)
        {
            _context?.Log($"Couldn't copy to the clipboard: {e.Message}"); // Pano başka programda açık.
            return false;
        }
    });

    public ValueTask DisposeAsync()
    {
        WindowsBanner.Release();
        WindowsTones.Release();
        _reader?.Dispose();
        return ValueTask.CompletedTask;
    }
}
