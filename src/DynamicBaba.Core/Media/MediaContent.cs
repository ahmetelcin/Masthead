using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.Media;

/// <summary>
/// Oynatıcı durumunu ada içeriğine çevirir. Oynatıcı konumu birkaç saniyede bir yeniler; ada süreyi
/// kendi ilerlettiği için yalnızca gerçekten bir şey değişince yeni içerik üretir.
/// </summary>
public sealed class MediaContent(string contentId)
{
    public const string PreviousAction = "previous", ToggleAction = "toggle", NextAction = "next", SourceAction = "source";

    private static readonly TimeSpan MaxDrift = TimeSpan.FromSeconds(0.4); // Sözler bundan fazla kaymamalı.
    /// <summary>Yeni şarkı bundan ileride başlamaz; ilerideyse konum önceki şarkınındır.</summary>
    private static readonly TimeSpan MaxStart = TimeSpan.FromSeconds(5);

    private MediaTrack? _track;
    private TimeSpan? _trackDuration;
    private MediaTimeline? _sample, _stale;
    private TimeSpan _anchor;
    private DateTimeOffset _anchorAt;
    private bool _playing;
    private IslandContent? _last;
    private DateTimeOffset _lastAt;

    /// <param name="source">Çalan uygulamanın adı; verilirse başkasına geçiren düğme olur.</param>
    /// <returns>Yayınlanacak içerik; adadaki hâlâ doğruysa <c>null</c>.</returns>
    public IslandContent? Update(MediaSnapshot media, byte[]? cover, DateTimeOffset now, Lyrics? lyrics = null, string? source = null)
    {
        var position = Follow(media, now);
        IslandAction?[] actions =
        [
            media.CanPrevious ? new(PreviousAction, "Önceki", new("\uE892")) : null,
            media.CanToggle ? media.IsPlaying ? new(ToggleAction, "Duraklat", new("\uE769")) : new(ToggleAction, "Oynat", new("\uE768")) : null,
            media.CanNext ? new(NextAction, "Sonraki", new("\uE893")) : null,
            source is not null ? new(SourceAction, source, new("\uE8AB")) : null,
        ];
        var next = new IslandContent(contentId, media.Track.Title, media.Track.Artist,
            cover is null ? new IslandIcon("\uE8D6") : new IslandIcon(Png: cover),
            Actions: actions.OfType<IslandAction>().ToArray(),
            Timeline: position is { } p && media.Timeline is { } t && t.Duration > TimeSpan.Zero
                ? new IslandTimeline(t.Duration, p, media.IsPlaying ? 1 : 0, CanSeek: media.CanSeek)
                : null,
            Layout: IslandLayout.Media, Playing: media.IsPlaying, Lyrics: lyrics);

        if (_last is not null && IsSame(_last, next, now - _lastAt))
            return null;
        _last = next;
        _lastAt = now;
        return next;
    }

    /// <summary>İçerik adadan kaldırıldı; sonraki güncelleme mutlaka yayınlanır.</summary>
    public void Forget() => _last = null;

    private TimeSpan? Follow(MediaSnapshot media, DateTimeOffset now)
    {
        var sample = media.Timeline;
        if (media.Track != _track)
        {
            // Şarkı adı ile süre ayrı olaylarla gelir; önceki şarkının konumu yenisine yazılmamalı.
            bool isOld = _track is not null && sample is not null
                && sample.Duration == _trackDuration && sample.Position > MaxStart;
            _stale = isOld ? sample : null;
            _track = media.Track;
            _trackDuration = isOld ? null : sample?.Duration;
        }

        if (sample != _sample)
        {
            _sample = sample;
            _anchor = sample?.Position ?? TimeSpan.Zero;
            _anchorAt = sample is null || sample.UpdatedAt > now ? now : sample.UpdatedAt;
            _trackDuration ??= sample?.Duration;
        }
        else if (media.IsPlaying != _playing)
        {
            // Duraklayınca veya sürünce yeni konum gelmediyse o ana kadarki konumdan devam edilir.
            _anchor = PositionAt(now, _playing);
            _anchorAt = now;
        }
        _playing = media.IsPlaying;
        return sample is null || sample == _stale ? null : PositionAt(now, _playing);
    }

    private TimeSpan PositionAt(DateTimeOffset now, bool playing) => playing ? _anchor + (now - _anchorAt) : _anchor;

    private static bool IsSame(IslandContent a, IslandContent b, TimeSpan elapsed)
    {
        if (!ReferenceEquals(a.Lyrics, b.Lyrics) || a.Playing != b.Playing || a.Title != b.Title || a.Text != b.Text || a.Icon?.Glyph != b.Icon?.Glyph
            || !ReferenceEquals(a.Icon?.Png, b.Icon?.Png) || !a.Actions!.SequenceEqual(b.Actions!))
            return false;
        if (a.Timeline is not { } x || b.Timeline is not { } y)
            return a.Timeline == b.Timeline;
        return x.Duration == y.Duration && x.Rate == y.Rate && x.CanSeek == y.CanSeek
            && (x.PositionAt(elapsed) - y.PositionAt(TimeSpan.Zero)).Duration() <= MaxDrift;
    }
}
