namespace DynamicBaba.Core.Media;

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
