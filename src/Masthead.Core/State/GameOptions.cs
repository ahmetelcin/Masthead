using Masthead.Core.Indicators;

namespace Masthead.Core.State;

/// <summary>Tam ekran oyun adayı gizlerken yine de kısa süre görünecekler ve oyun sırasındaki davranış.</summary>
/// <param name="Volume">Ses değişince.</param>
/// <param name="Messages">Bildirim gelince.</param>
/// <param name="Brightness">Parlaklık değişince.</param>
public sealed record GameOptions(bool Volume = false, bool Messages = false, bool Brightness = false)
{
    /// <summary>Oyun adanın durduğu ekrandaysa bunlar yalnızca orada görünür, öteki ekrandaki ada göstermez.</summary>
    public bool OnlyThere { get; init; }

    /// <summary>Oyun açılınca oyun modu kendiliğinden açılır.</summary>
    public bool Auto { get; init; } = true;

    /// <summary>Oyun modunda ada, oyunun ekranında nasıl durur?</summary>
    public GameIsland Island { get; init; }

    /// <summary>Oyun moduna geçilince kısaca yazar.</summary>
    public bool Announce { get; init; } = true;

    /// <summary>Acelesi olmayan ağ işleri oyun bitene kadar bekler, yoklamalar seyrekleşir.</summary>
    public bool Quiet { get; init; } = true;

    /// <summary>Oyun modunda adanın çizeceği en çok kare, efektsiz; 0 ise her zamanki kalite.</summary>
    public int MaxFps { get; init; }

    /// <summary>Sonar ses tuşlarını yönetirken göstergeyi onun eklentisi verir.</summary>
    private const string VolumeModule = "volume", SonarModule = "sonar", TestModule = "test", MessageModule = "notices";

    public bool Shows(NotificationEntry notice) => notice switch
    {
        { Key.ModuleId: GameNotice.ModuleId } => Announce,
        { Transient: false } => Messages && notice.Key.ModuleId is MessageModule or TestModule,
        { Key: { ModuleId: IndicatorContent.ModuleId, ContentId: IndicatorContent.BrightnessId } } => Brightness,
        _ => Volume && notice.Key.ModuleId is VolumeModule or SonarModule or TestModule,
    };
}
