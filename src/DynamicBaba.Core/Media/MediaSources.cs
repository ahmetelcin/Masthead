namespace DynamicBaba.Core.Media;

public sealed record MediaSource(string Id, bool Playing);

/// <summary>
/// Birden çok uygulama medya oturumu açtığında adanın hangisini göstereceğini seçer. Çalanın üstüne
/// geçilmez; gösterilen susmuşken başkası çalmaya başlarsa ona geçilir. Kullanıcı elle de değiştirebilir.
/// </summary>
public sealed class MediaSources
{
    private IReadOnlyList<MediaSource> _all = [];

    public IReadOnlyList<MediaSource> All => _all;

    public string? Current { get; private set; }

    /// <returns>Gösterilecek kaynak değiştiyse <c>true</c>.</returns>
    public bool Update(IReadOnlyList<MediaSource> sources)
    {
        var started = sources.FirstOrDefault(s => s.Playing && _all.FirstOrDefault(o => o.Id == s.Id) is not { Playing: true });
        var current = sources.FirstOrDefault(s => s.Id == Current);
        _all = sources;
        if (current is null)
        {
            // Spotify müzik için açılmıştır; tarayıcıdaki videodan önce gelir.
            return Set(sources.OrderByDescending(s => s.Playing).ThenByDescending(s => SpotifyApp.IsSource(s.Id)).FirstOrDefault()?.Id);
        }
        return !current.Playing && started is not null && Set(started.Id);
    }

    /// <summary>Kullanıcının seçtiği kaynağa geçer.</summary>
    public bool Select(string id) => _all.Any(s => s.Id == id) && Set(id);

    private bool Set(string? id)
    {
        if (id == Current)
            return false;
        Current = id;
        return true;
    }
}
