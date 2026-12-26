using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Audio;

/// <summary>Windows'un varsayılan çıkışının sesi.</summary>
/// <param name="Device">Varsayılan çıkış aygıtı.</param>
public sealed record VolumeState(string Device, double Level, bool Muted);

public static class VolumeContent
{
    public const string ContentId = "volume", SliderId = "master", MuteAction = "mute";

    /// <summary>Ses tuşlarını kendisi yöneten eklentiler bu sayfanın yerine geçer (<see cref="IslandContent.Replaces"/>).</summary>
    public static ContentKey Page { get; } = new("volume", ContentId);

    public static IslandContent Build(VolumeState state) => new(ContentId, Texts.Get("page.volume"), state.Device, Icon(state),
        PanelOnly: true,
        Sliders: [new IslandSlider(SliderId, Texts.Get("volume.master"), state.Level, new IslandAction(MuteAction, Texts.Get("volume.muteMaster"), Icon(state), state.Muted))],
        Facts: [new IslandFact(ClosedSlot.Volume, state.Muted ? Texts.Get("volume.silent") : PercentText(state), Icon(state))]);

    /// <returns>Kullanıcının fark edeceği bir değişiklik yoksa <c>null</c>.</returns>
    public static IslandContent? Notice(VolumeState? before, VolumeState now)
    {
        if (before is null)
            return null;
        // Aygıt değişince ses düzeyi de değişir; önemli olan yeni aygıttır.
        if (before.Device != now.Device)
            return new IslandContent("device", Texts.Get("volume.output"), now.Device, Icon(now));
        if (Percent(before) == Percent(now) && before.Muted == now.Muted)
            return null;
        // Kimliği sayfanınkidir: sayfanın yerine geçen varsa bu gösterge de susar.
        return new IslandContent(ContentId, now.Muted ? Texts.Get("volume.silent") : PercentText(now),
            now.Device, Icon(now), now.Muted ? 0 : now.Level);
    }

    private static int Percent(VolumeState state) => (int)Math.Round(state.Level * 100);

    private static string PercentText(VolumeState state) => Phrases.Percent(Percent(state));

    private static IslandIcon Icon(VolumeState state) => LevelIcon(state.Level, state.Muted);

    public static IslandIcon LevelIcon(double level, bool muted) => new(muted ? "\uE74F" : (int)Math.Round(level * 100) switch
    {
        0 => "\uE992",
        <= 33 => "\uE993",
        <= 66 => "\uE994",
        _ => "\uE995",
    });
}
