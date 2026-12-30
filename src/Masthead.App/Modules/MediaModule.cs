using System.Globalization;
using System.Runtime.InteropServices;
using Masthead.App.Platform;
using Masthead.Core.Content;
using Masthead.Core.Media;
using Masthead.Core.Modules;
using Windows.Media.Control;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Masthead.App.Modules;

/// <summary>
/// Çalan şarkıyı Windows'un medya oturumlarından okur; birden çok uygulama varsa aralarında geçilir. Olaylar yalnızca işaret bırakır;
/// okuma ve yayın tek döngüde, sırayla yapılır.
/// </summary>
/// <param name="wantsLyrics">Sözler kapalıysa hiç aranmaz.</param>
public sealed class MediaModule(Func<bool> wantsLyrics) : IIslandModule
{
    /// <summary>Ad ayar dosyalarında kayıtlı; yalnızca Spotify'ı okuduğu günlerden kalma.</summary>
    public const string ModuleId = "spotify";
    public const string ContentId = "now";
    private const string SourcePrefix = "source:";

    [Flags]
    private enum Dirty { None = 0, Sessions = 1, Track = 2, State = 4, Playback = 8 }

    private static readonly TimeSpan HideAfterPause = TimeSpan.FromMinutes(1);
    /// <summary>Tarayıcı şarkı geçerken adı boşaltır veya oturumu kapatıp yeniden açar; sayfa bu kadar yerinde bekler.</summary>
    private static readonly TimeSpan KeepWhenLost = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5), NotReadyDelay = TimeSpan.FromSeconds(0.5);
    /// <summary>ERROR_NOT_READY: şarkı değişirken olağandır.</summary>
    private const int NotReady = unchecked((int)0x80070015);
    /// <summary>Kapak olaysız da değişebilir; şarkı değişince bu aralıklarla yeniden bakılır.</summary>
    private static readonly TimeSpan[] CoverChecks = [TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(4)];

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly MediaSources _sources = new();
    private readonly LyricsClient _lyricsClient = new();
    private readonly CancellationTokenSource _stop = new();
    private MediaContent _content = new(ContentId);
    private CoverGate _coverGate = new();
    private IReadOnlyList<Session> _sessions = [];
    /// <summary>Uygulama kimliğine göre ikon ve ad; sırası görülme sırasıdır, ikonlar yer değiştirmez.</summary>
    private readonly Dictionary<string, IslandSource> _apps = [];
    private string? _picked;
    private Task<Lyrics?>? _search;
    private (MediaTrack Track, TimeSpan Duration)? _searched;
    private Lyrics? _lyrics;
    private int _dirty;
    private Manager? _manager;
    private volatile Session? _session;
    private MediaTrack? _track;
    private byte[]? _cover;
    /// <summary>Bu şarkının kapağı kare; henüz okunmadıysa <c>false</c>.</summary>
    private bool _squareCover;
    /// <summary>Oynatıcı bilgiyi o an veremedi, az sonra yeniden okunur; eldeki şarkı adada kalır.</summary>
    private bool _notReady;
    private DateTimeOffset _trackSince;
    private int _coverChecks;
    private DateTimeOffset? _hideAt;
    private bool _shown;
    /// <summary>Adada duran şarkının bilgisi bu andan beri yok.</summary>
    private DateTimeOffset? _lostAt;

    public string Id => ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        var dirty = Dirty.Sessions;
        while (true)
        {
            var wait = Timeout.InfiniteTimeSpan;
            try
            {
                await RefreshAsync(context, dirty);
                wait = NextCheck();
            }
            catch (Exception e)
            {
                // Oynatıcı kapanırken yarım kalan çağrılar olağandır; baştan bağlanılır.
                context.Log("Couldn't read the media session, will try again", e);
                Watch([]);
                Attach(null);
                Hide(context);
                await Task.Delay(RetryDelay, ct);
                dirty = Dirty.Sessions;
                continue;
            }
            await _wake.WaitAsync(wait, ct);
            dirty = (Dirty)Interlocked.Exchange(ref _dirty, 0);
        }
    }

    private async Task RefreshAsync(IIslandContext context, Dirty dirty)
    {
        if (_manager is null)
        {
            _manager = await Manager.RequestAsync().OnPool();
            _manager.SessionsChanged += OnSessionsChanged;
        }
        if (dirty.HasFlag(Dirty.Sessions))
        {
            Watch([.. _manager.GetSessions().DistinctBy(s => s.SourceAppUserModelId)]);
            dirty |= Dirty.Playback | Dirty.Track;
        }
        if (_shown && _picked is null && _sources.Current is { } current && _sessions.All(s => s.SourceAppUserModelId != current)
            // Bu arada başlatılan başka oynatıcıya hemen geçilir; zaten çalan beklemeye engel değildir.
            && !_sessions.Any(s => IsPlaying(s) && !_sources.All.Any(o => o.Playing && o.Id == s.SourceAppUserModelId)))
        {
            Lose(context);
            if (_shown)
                return;
            dirty |= Dirty.Sessions | Dirty.Playback;
        }
        if (dirty.HasFlag(Dirty.Playback))
        {
            _sources.Update([.. _sessions.Select(s => new MediaSource(s.SourceAppUserModelId, IsPlaying(s)))]);
            dirty |= Dirty.State;
        }
        if (Interlocked.Exchange(ref _picked, null) is { } picked && _apps.FirstOrDefault(a => a.Value.Id == picked).Key is { } app)
            _sources.Select(app);
        if (dirty.HasFlag(Dirty.Sessions) || _session?.SourceAppUserModelId != _sources.Current)
        {
            Attach(_sessions.FirstOrDefault(s => s.SourceAppUserModelId == _sources.Current));
            dirty |= Dirty.Track;
        }
        if (_session is not { } session)
        {
            Hide(context);
            return;
        }

        var now = DateTimeOffset.UtcNow;
        bool checkCover = _coverChecks < CoverChecks.Length && now >= _trackSince + CoverChecks[_coverChecks];
        if (checkCover)
            _coverChecks++;
        if (checkCover || _notReady || dirty.HasFlag(Dirty.Track))
            await ReadTrackAsync(context, session);
        if (_track is null)
        {
            Lose(context);
            return;
        }

        // Şarkı değişirken Windows bir an hiçbir şey vermeyebilir.
        if (session.GetPlaybackInfo() is not { Controls: { } controls } || session.GetTimelineProperties() is not { } timeline)
        {
            _notReady = true;
            return;
        }
        _lostAt = null;
        now = DateTimeOffset.UtcNow;
        bool playing = IsPlaying(session);
        var media = new MediaSnapshot(_track,
            timeline.EndTime > TimeSpan.Zero ? new MediaTimeline(timeline.EndTime, timeline.Position, timeline.LastUpdatedTime) : null,
            playing, controls.IsPlayPauseToggleEnabled || controls.IsPauseEnabled || controls.IsPlayEnabled,
            controls.IsNextEnabled, controls.IsPreviousEnabled, controls.IsPlaybackPositionEnabled);

        if (playing)
        {
            _hideAt = null;
            _shown = true;
        }
        else if (_shown)
        {
            _hideAt ??= now + HideAfterPause;
            if (now >= _hideAt)
                Hide(context);
        }
        // Açılışta zaten duraklatılmışsa çalana kadar gösterilmez.
        FollowLyrics(context, session, media);
        var content = _content.Update(media, _cover, now, _lyrics, Sources());
        if (!_shown)
            _content.Forget();
        else if (content is not null)
            context.Publish(content);
    }

    /// <returns>Seçilecek başka uygulama yoksa <c>null</c>.</returns>
    private IslandSource[]? Sources()
    {
        if (_sources.All.Count < 2)
            return null;
        foreach (var source in _sources.All.Where(s => !_apps.ContainsKey(s.Id)))
        {
            var (name, icon) = ShellApp.Describe(source.Id);
            _apps[source.Id] = new IslandSource($"{SourcePrefix}{_apps.Count}", name, icon is null ? null : new IslandIcon(Png: icon));
        }
        return [.. _sources.All.Select(s => _apps[s.Id] with { Selected = s.Id == _sources.Current, Playing = s.Playing })
            .OrderBy(s => int.Parse(s.Id.AsSpan(SourcePrefix.Length), CultureInfo.InvariantCulture))];
    }

    private static bool IsPlaying(Session session) =>
        session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

    /// <summary>
    /// Sözü arka planda arar; bulununca döngü uyanır. Yalnızca şarkılar için: tarayıcıdaki videonun
    /// adı dışarı gönderilmez (<see cref="SongRule"/>).
    /// </summary>
    private void FollowLyrics(IIslandContext context, Session session, MediaSnapshot media)
    {
        if (!wantsLyrics() || !SongRule.IsSong(session.SourceAppUserModelId, media.Track, media.Timeline?.Duration, _squareCover))
        {
            (_search, _searched, _lyrics) = (null, null, null);
            return;
        }
        if (_searched is { } last && last.Track != media.Track)
            (_search, _searched, _lyrics) = (null, null, null);
        // Süre, adın arkasından gelir; ilk kapak denetimine kadar önceki şarkının olabilir.
        if (_coverChecks > 0 && media.IsPlaying && media.Track.Artist.Length > 0 && media.Timeline is { } timeline
            && (_searched is not { } done || (done.Duration - timeline.Duration).Duration() > TimeSpan.FromSeconds(2)))
        {
            _searched = (media.Track, timeline.Duration);
            _lyrics = null;
            _search = _lyricsClient.FindAsync(media.Track, timeline.Duration, _stop.Token);
            _search.ContinueWith(_ => Signal(Dirty.State), TaskScheduler.Default);
        }
        if (_search is not { IsCompleted: true } search)
            return;
        _search = null;
        if (search.IsCompletedSuccessfully)
            _lyrics = search.Result;
        else
            context.Log($"Couldn't get the lyrics: {search.Exception?.InnerException?.Message ?? "timed out"}");
    }

    private async Task ReadTrackAsync(IIslandContext context, Session session)
    {
        var properties = await ReadPropertiesAsync(session);
        _notReady = properties is null;
        if (properties is null)
            return;
        var track = new MediaTrack(properties.Title ?? "", properties.Artist ?? "", properties.AlbumTitle ?? "");
        if (track.Title.Length == 0)
        {
            _track = null;
            return;
        }
        if (track != _track)
        {
            _track = track;
            _cover = null;
            _squareCover = false;
            _trackSince = DateTimeOffset.UtcNow;
            _coverChecks = 0;
        }
        if (properties.Thumbnail is not { } thumbnail)
            return;
        try
        {
            if (await CoverImage.ReadAsync(thumbnail) is not { } image)
                return;
            // Okurken şarkı değiştiyse resmin hangisine ait olduğu bilinemez; değişim olayı yeniden okutur.
            var after = await ReadPropertiesAsync(session);
            if (after?.Title != track.Title || after.AlbumTitle != properties.AlbumTitle)
            {
                Signal(Dirty.Track);
                return;
            }
            // Son denetimde hâlâ aynıysa eskiden kalma değildir: albümü yazmayan tarayıcıda aynı albümün sonraki şarkısıdır.
            if (_coverGate.Accept(track, image, out bool isNew, settled: _coverChecks == CoverChecks.Length) && (isNew || _cover is null))
                (_cover, _squareCover) = await CoverImage.ToPngAsync(image);
        }
        catch (Exception e) // Kapak olmadan da şarkı gösterilir.
        {
            context.Log("Couldn't read the cover", e);
        }
    }

    /// <returns>O an okunamıyorsa <c>null</c>.</returns>
    private static async Task<GlobalSystemMediaTransportControlsSessionMediaProperties?> ReadPropertiesAsync(Session session)
    {
        try
        {
            return await session.TryGetMediaPropertiesAsync().OnPool();
        }
        catch (COMException e) when (e.HResult == NotReady)
        {
            return null;
        }
    }

    private TimeSpan NextCheck()
    {
        if (_lostAt is { } lost)
        {
            var left = lost + KeepWhenLost - DateTimeOffset.UtcNow;
            return left > TimeSpan.Zero ? left + TimeSpan.FromMilliseconds(20) : TimeSpan.Zero;
        }
        if (_session is not null && _notReady)
            return NotReadyDelay;
        if (_session is null || _track is null)
            return Timeout.InfiniteTimeSpan;
        DateTimeOffset? next = _shown ? _hideAt : null;
        if (_coverChecks < CoverChecks.Length)
        {
            var cover = _trackSince + CoverChecks[_coverChecks];
            next = next is null || cover < next ? cover : next;
        }
        if (next is not { } at)
            return Timeout.InfiniteTimeSpan;
        var wait = at - DateTimeOffset.UtcNow;
        return wait > TimeSpan.Zero ? wait + TimeSpan.FromMilliseconds(20) : TimeSpan.Zero;
    }

    /// <summary>Şarkı bir an görünmüyor; geri gelmezse kaldırılır.</summary>
    private void Lose(IIslandContext context)
    {
        _lostAt ??= DateTimeOffset.UtcNow;
        if (!_shown || DateTimeOffset.UtcNow - _lostAt >= KeepWhenLost)
            Hide(context);
    }

    private void Hide(IIslandContext context)
    {
        if (_shown)
            context.Remove(ContentId);
        _shown = false;
        _hideAt = _lostAt = null;
        _content.Forget();
    }

    public async Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        if (actionId.StartsWith(SourcePrefix, StringComparison.Ordinal))
        {
            _picked = actionId;
            Signal(Dirty.State);
            return;
        }
        if (_session is not { } session)
            return;
        await Send(() => actionId switch
        {
            MediaContent.PreviousAction => session.TrySkipPreviousAsync().OnPool(),
            MediaContent.NextAction => session.TrySkipNextAsync().OnPool(),
            _ => session.TryTogglePlayPauseAsync().OnPool(),
        });
    }

    public Task OnSeekAsync(string contentId, TimeSpan position, CancellationToken ct) =>
        _session is { } session ? Send(() => session.TryChangePlaybackPositionAsync(position.Ticks).OnPool()) : Task.CompletedTask;

    /// <summary>Oynatıcı o sırada kapanmış olabilir; komutun başarısızlığı modülü kapatmamalı.</summary>
    private async Task Send(Func<Task<bool>> command)
    {
        try
        {
            await command();
        }
        catch (Exception)
        {
            Signal(Dirty.Sessions);
        }
    }

    /// <summary>Hangisinin çaldığını bilmek için hepsinin çalma durumu dinlenir.</summary>
    private void Watch(IReadOnlyList<Session> sessions)
    {
        foreach (var old in _sessions)
        {
            try
            {
                old.PlaybackInfoChanged -= OnPlaybackChanged;
            }
            catch (Exception)
            {
                // Oturumun sahibi kapanmış; olaylar zaten gelmez.
            }
        }
        _sessions = sessions;
        foreach (var session in sessions)
            session.PlaybackInfoChanged += OnPlaybackChanged;
    }

    private void Attach(Session? session)
    {
        if (_session is { } old)
        {
            try
            {
                old.MediaPropertiesChanged -= OnTrackChanged;
                old.TimelinePropertiesChanged -= OnTimelineChanged;
            }
            catch (Exception)
            {
                // Oturumun sahibi kapanmış; olaylar zaten gelmez.
            }
        }
        if (session?.SourceAppUserModelId != _session?.SourceAppUserModelId)
        {
            // Başka uygulama: önceki şarkıdan kalan konum ve kapak yenisine karışmasın.
            (_content, _coverGate, _track, _cover, _squareCover, _hideAt) = (new(ContentId), new(), null, null, false, null);
        }
        _session = session;
        if (session is null)
        {
            _track = null;
            _cover = null;
            return;
        }
        session.MediaPropertiesChanged += OnTrackChanged;
        session.TimelinePropertiesChanged += OnTimelineChanged;
    }

    /// <summary>Panel açılınca bir kez bakılır: söz ayarı bu arada açılmış olabilir.</summary>
    public Task OnSettingsAsync(CancellationToken ct)
    {
        Signal(Dirty.State);
        return Task.CompletedTask;
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        if (open)
            Signal(Dirty.State);
        return Task.CompletedTask;
    }

    private void OnSessionsChanged(Manager sender, SessionsChangedEventArgs args) => Signal(Dirty.Sessions);
    private void OnTrackChanged(Session sender, MediaPropertiesChangedEventArgs args) => Signal(Dirty.Track);
    private void OnPlaybackChanged(Session sender, PlaybackInfoChangedEventArgs args) => Signal(Dirty.Playback);
    private void OnTimelineChanged(Session sender, TimelinePropertiesChangedEventArgs args) => Signal(Dirty.State);

    private void Signal(Dirty dirty)
    {
        Interlocked.Or(ref _dirty, (int)dirty);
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
        if (_manager is not null)
            _manager.SessionsChanged -= OnSessionsChanged;
        _stop.Cancel();
        _lyricsClient.Dispose();
        Watch([]);
        Attach(null);
        return ValueTask.CompletedTask;
    }
}
