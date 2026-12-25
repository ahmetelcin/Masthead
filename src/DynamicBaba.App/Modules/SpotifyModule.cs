using DynamicBaba.App.Platform;
using DynamicBaba.Core.Media;
using DynamicBaba.Core.Modules;
using Windows.Media.Control;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace DynamicBaba.App.Modules;

/// <summary>
/// Spotify'da çalan şarkıyı Windows'un medya oturumundan okur. Olaylar yalnızca işaret bırakır;
/// okuma ve yayın tek döngüde, sırayla yapılır.
/// </summary>
public sealed class SpotifyModule : IIslandModule
{
    public const string ModuleId = "spotify";
    public const string ContentId = "now";

    [Flags]
    private enum Dirty { None = 0, Sessions = 1, Track = 2, State = 4 }

    private static readonly TimeSpan HideAfterPause = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    /// <summary>Kapak olaysız da değişebilir; şarkı değişince bu aralıklarla yeniden bakılır.</summary>
    private static readonly TimeSpan[] CoverChecks = [TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(4)];

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly MediaContent _content = new(ContentId);
    private readonly CoverGate _coverGate = new();
    private int _dirty;
    private Manager? _manager;
    private volatile Session? _session;
    private MediaTrack? _track;
    private byte[]? _cover;
    private DateTimeOffset _trackSince;
    private int _coverChecks;
    private DateTimeOffset? _hideAt;
    private bool _shown;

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
                // Spotify kapanırken yarım kalan çağrılar olağandır; baştan bağlanılır.
                context.Log("Medya oturumu okunamadı, yeniden denenecek", e);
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
            var found = _manager.GetSessions().FirstOrDefault(s => SpotifyApp.IsSource(s.SourceAppUserModelId));
            Attach(found);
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
        if (checkCover || dirty.HasFlag(Dirty.Track))
            await ReadTrackAsync(context, session);
        if (_track is null)
        {
            Hide(context);
            return;
        }

        var playback = session.GetPlaybackInfo();
        var controls = playback.Controls;
        var timeline = session.GetTimelineProperties();
        now = DateTimeOffset.UtcNow;
        bool playing = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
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
        var content = _content.Update(media, _cover, now);
        if (!_shown)
            _content.Forget();
        else if (content is not null)
            context.Publish(content);
    }

    private async Task ReadTrackAsync(IIslandContext context, Session session)
    {
        var properties = await session.TryGetMediaPropertiesAsync().OnPool();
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
            var after = await session.TryGetMediaPropertiesAsync().OnPool();
            if (after.Title != track.Title || after.AlbumTitle != properties.AlbumTitle)
            {
                Signal(Dirty.Track);
                return;
            }
            if (_coverGate.Accept(track, image, out bool isNew) && (isNew || _cover is null))
                _cover = await CoverImage.ToPngAsync(image);
        }
        catch (Exception e) // Kapak olmadan da şarkı gösterilir.
        {
            context.Log("Kapak okunamadı", e);
        }
    }

    private TimeSpan NextCheck()
    {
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

    private void Hide(IIslandContext context)
    {
        if (_shown)
            context.Remove(ContentId);
        _shown = false;
        _hideAt = null;
        _content.Forget();
    }

    public async Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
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

    /// <summary>Spotify o sırada kapanmış olabilir; komutun başarısızlığı modülü kapatmamalı.</summary>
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

    private void Attach(Session? session)
    {
        if (_session is { } old)
        {
            try
            {
                old.MediaPropertiesChanged -= OnTrackChanged;
                old.PlaybackInfoChanged -= OnPlaybackChanged;
                old.TimelinePropertiesChanged -= OnTimelineChanged;
            }
            catch (Exception)
            {
                // Oturumun sahibi kapanmış; olaylar zaten gelmez.
            }
        }
        _session = session;
        if (session is null)
        {
            _track = null;
            _cover = null;
            return;
        }
        session.MediaPropertiesChanged += OnTrackChanged;
        session.PlaybackInfoChanged += OnPlaybackChanged;
        session.TimelinePropertiesChanged += OnTimelineChanged;
    }

    private void OnSessionsChanged(Manager sender, SessionsChangedEventArgs args) => Signal(Dirty.Sessions);
    private void OnTrackChanged(Session sender, MediaPropertiesChangedEventArgs args) => Signal(Dirty.Track);
    private void OnPlaybackChanged(Session sender, PlaybackInfoChangedEventArgs args) => Signal(Dirty.State);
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
        Attach(null);
        return ValueTask.CompletedTask;
    }
}
