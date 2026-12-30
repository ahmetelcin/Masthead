namespace Masthead.Performance;

/// <summary>Tam ekran olunca oyun sanılmaması gereken programlar; video izlemek oyun raporu çıkarmasın.</summary>
public static class GameProgram
{
    private static readonly HashSet<string> Others = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "chrome", "msedge", "msedgewebview2", "firefox", "zen", "opera", "opera_gx", "brave", "vivaldi", "arc", "librewolf", "chromium",
        "vlc", "mpc-hc64", "mpc-hc", "mpc-be64", "mpv", "potplayermini64", "potplayer64", "video.ui", "microsoft.media.player", "netflix",
        "discord", "spotify", "claude", "code", "devenv", "powerpnt", "obs64", "applicationframehost", "lockapp", "logonui", "screenclippinghost", "masthead",
    };

    /// <param name="name">Uzantısız program adı.</param>
    public static bool CanBe(string name) => name.Length > 0 && !Others.Contains(name);
}
