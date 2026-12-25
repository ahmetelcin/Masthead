using System.Globalization;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Sonar;

namespace DynamicBaba.Core.Audio;

public enum VolumeSource { Windows, Sonar }

/// <summary>Ses tuşlarının değiştirdiği ses.</summary>
/// <param name="Device">Varsayılan çıkış aygıtı.</param>
/// <param name="Source">Sonar açıkken tuşlar Windows aygıtını değil Sonar'ın ana sesini değiştirir.</param>
public sealed record VolumeState(string Device, double Level, bool Muted, VolumeSource Source);

public static class VolumeContent
{
    public const string ContentId = "volume", SliderId = "master", MuteAction = "mute";

    private const string SonarDevice = "SteelSeries Sonar";

    /// <summary>
    /// Sonar'ın sanal aygıtının Windows sesi, Sonar sayfasındaki bir kanalın aynısıdır.
    /// </summary>
    public static bool IsSonarDevice(string name) => name.Contains(SonarDevice, StringComparison.OrdinalIgnoreCase);

    public static IslandContent Build(VolumeState state) => new(ContentId, "Ses", Name(state), Icon(state),
        PanelOnly: true,
        Sliders: [new IslandSlider(SliderId, "Ana ses", state.Level, new IslandAction(MuteAction, "Ana sesi sustur", Icon(state), state.Muted))],
        Facts: [new IslandFact(ClosedSlot.Volume, state.Muted ? "Sessiz" : PercentText(state), Icon(state))],
        // Sonar'ın sayfasında ana ses zaten var.
        JoinTo: state.Source == VolumeSource.Sonar ? SonarContent.Page : null);

    /// <returns>Kullanıcının fark edeceği bir değişiklik yoksa <c>null</c>.</returns>
    public static IslandContent? Notice(VolumeState? before, VolumeState now)
    {
        if (before is null)
            return null;
        // Aygıt değişince ses düzeyi de değişir; önemli olan yeni aygıttır.
        if (before.Device != now.Device || before.Source != now.Source)
            return new IslandContent("device", "Ses çıkışı", Name(now), Icon(now));
        if (Percent(before) == Percent(now) && before.Muted == now.Muted)
            return null;
        return new IslandContent("level", now.Muted ? "Sessiz" : PercentText(now),
            Name(now), Icon(now), now.Muted ? 0 : now.Level);
    }

    private static int Percent(VolumeState state) => (int)Math.Round(state.Level * 100);

    private static string PercentText(VolumeState state) => string.Create(CultureInfo.InvariantCulture, $"%{Percent(state)}");

    private static string Name(VolumeState state) => state.Source == VolumeSource.Sonar ? "Sonar ana ses" : state.Device;

    private static IslandIcon Icon(VolumeState state) => new(state.Muted ? "\uE74F" : Percent(state) switch
    {
        0 => "\uE992",
        <= 33 => "\uE993",
        <= 66 => "\uE994",
        _ => "\uE995",
    });
}
