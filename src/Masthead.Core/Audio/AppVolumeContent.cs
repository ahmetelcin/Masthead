using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Audio;

/// <param name="Id">Programın dosya adı; aynı programın bütün sesleri birlikte değişir.</param>
/// <param name="Active">Şu an ses çıkarıyor.</param>
public sealed record AppVolume(string Id, string Name, double Level, bool Muted, bool Active, byte[]? Icon = null);

/// <summary>Ses sayfasının altında, ses çıkaran uygulamalar.</summary>
public static class AppVolumeContent
{
    public const string ContentId = "apps";
    /// <summary>İkinci menü sayfadan uzun olmasın: iki sütun, üç satır.</summary>
    public const int MaxApps = 6;

    private const string MutePrefix = "mute:";

    /// <returns>Ses açan uygulama yoksa <c>null</c>.</returns>
    public static IslandContent? Build(IReadOnlyList<AppVolume> apps) => apps.Count == 0 ? null
        : new IslandContent(ContentId, Texts.Get("volume.apps"), Icon: new IslandIcon("\uE71D"), PanelOnly: true, CompanionOf: new("volume", VolumeContent.ContentId),
            Sliders: [.. apps.OrderByDescending(a => a.Active).Take(MaxApps).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(a => new IslandSlider(a.Id, a.Name, a.Level, new IslandAction(MutePrefix + a.Id, Texts.Format("volume.muteApp", ("name", a.Name)),
                    a.Muted ? new IslandIcon("\uE74F") : a.Icon is { } png ? new IslandIcon(Png: png) : new IslandIcon("\uE767"), a.Muted)))]);

    /// <returns>Sustur düğmesi değilse <c>null</c>.</returns>
    public static string? MutedApp(string actionId) =>
        actionId.StartsWith(MutePrefix, StringComparison.Ordinal) ? actionId[MutePrefix.Length..] : null;

    public static bool IsSame(IReadOnlyList<AppVolume> a, IReadOnlyList<AppVolume> b) => a.SequenceEqual(b);
}
