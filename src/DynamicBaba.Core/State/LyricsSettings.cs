namespace DynamicBaba.Core.State;

/// <summary>Adları ayar dosyasına yazılır, değiştirilmemeli.</summary>
public enum LyricsMode
{
    /// <summary>Sözler hiç aranmaz.</summary>
    Off,
    PanelOnly,
    /// <summary>Kapalı adanın yanında da; orada bir pencere varsa gizlenir.</summary>
    WhenClear,
    Always,
}

public enum LyricsPlace { Below, Left, Right }

public sealed record LyricsSettings(LyricsMode Mode, LyricsPlace Place)
{
    public static LyricsSettings Default { get; } = new(LyricsMode.Always, LyricsPlace.Below);
}
