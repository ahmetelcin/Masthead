using Masthead.Core.Indicators;

namespace Masthead.Core.State;

/// <summary>Tam ekran oyun adayı gizlerken yine de kısa süre görünecekler.</summary>
/// <param name="Volume">Ses ve parlaklık değişince.</param>
/// <param name="Messages">Bildirim gelince.</param>
public sealed record GameNotices(bool Volume = false, bool Messages = false)
{
    /// <summary>Sonar ses tuşlarını yönetirken göstergeyi onun eklentisi verir.</summary>
    private const string VolumeModule = "volume", SonarModule = "sonar", TestModule = "test", MessageModule = "notices";

    public bool Shows(NotificationEntry notice) => notice.Transient
        ? Volume && (notice.Key.ModuleId is VolumeModule or SonarModule or TestModule || notice.Key is { ModuleId: IndicatorContent.ModuleId, ContentId: IndicatorContent.BrightnessId })
        : Messages && notice.Key.ModuleId is MessageModule or TestModule;
}
