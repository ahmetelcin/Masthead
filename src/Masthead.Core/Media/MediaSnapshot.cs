namespace Masthead.Core.Media;

public sealed record MediaTrack(string Title, string Artist, string Album);

/// <param name="UpdatedAt">Kaynağın konumu ölçtüğü an.</param>
public sealed record MediaTimeline(TimeSpan Duration, TimeSpan Position, DateTimeOffset UpdatedAt);

/// <summary>Medya oynatıcının o anki durumu; Windows türü taşımaz.</summary>
public sealed record MediaSnapshot(
    MediaTrack Track,
    MediaTimeline? Timeline,
    bool IsPlaying,
    bool CanToggle = true,
    bool CanNext = true,
    bool CanPrevious = true,
    bool CanSeek = true);

public static class SpotifyApp
{
    /// <summary>Masaüstü sürümü exe adıyla, Microsoft Store sürümü paket adıyla görünür.</summary>
    public static bool IsSource(string? appId) => appId is not null
        && (appId.Equals("Spotify.exe", StringComparison.OrdinalIgnoreCase)
            || appId.Equals("Spotify", StringComparison.OrdinalIgnoreCase)
            || appId.StartsWith("SpotifyAB.SpotifyMusic_", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Sözü aranacak şarkıyı videodan ayırır; videoların adı dışarı gitmez. Tarayıcı hangi sitenin çaldığını söylemez,
/// ama YouTube Music gibi müzik siteleri albümü veya kare kapağı verir, video siteleri geniş bir kare.
/// </summary>
public static class SongRule
{
    /// <summary>Daha uzunu podcast, canlı yayın veya karışık listedir.</summary>
    private static readonly TimeSpan MaxLength = TimeSpan.FromMinutes(15);

    public static bool IsSong(string? appId, MediaTrack track, TimeSpan? length, bool squareCover) =>
        SpotifyApp.IsSource(appId)
        || track.Artist.Length > 0 && length > TimeSpan.Zero && length <= MaxLength && (track.Album.Length > 0 || squareCover);

    public static bool IsSquare(uint width, uint height) => width > 0 && Math.Abs((double)width - height) <= 0.02 * Math.Max(width, height);
}
