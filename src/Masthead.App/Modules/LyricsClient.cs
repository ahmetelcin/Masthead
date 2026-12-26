using System.Net.Http;
using Masthead.Core.Media;

namespace Masthead.App.Modules;

/// <summary>Zamanlı sözleri LRCLIB'den alır. Dışarı yalnızca şarkı ve sanatçı adı gönderilir.</summary>
internal sealed class LyricsClient : IDisposable
{
    private const int MaxSaved = 40;

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 4 * 1024 * 1024 };
    private readonly Dictionary<(MediaTrack, int), Lyrics?> _saved = [];

    public LyricsClient() => _http.DefaultRequestHeaders.UserAgent.ParseAdd("lyrics-client/1.0");

    /// <returns>Söz bulunamadıysa <c>null</c>; ağ hatasında hata fırlatır.</returns>
    public async Task<Lyrics?> FindAsync(MediaTrack track, TimeSpan duration, CancellationToken ct)
    {
        var key = (track, (int)duration.TotalSeconds);
        if (_saved.TryGetValue(key, out var known))
            return known;
        Lyrics? found = null;
        foreach (var (artist, title) in LrcLib.Artists(track.Artist).SelectMany(a => LrcLib.Titles(track.Title).Select(t => (a, t))))
        {
            using var response = await _http.GetAsync(LrcLib.Search(title, artist), ct);
            response.EnsureSuccessStatusCode();
            found = LrcLib.Pick(await response.Content.ReadAsStringAsync(ct), duration);
            if (found is not null)
                break;
        }
        if (_saved.Count >= MaxSaved)
            _saved.Clear();
        return _saved[key] = found;
    }

    public void Dispose() => _http.Dispose();
}
