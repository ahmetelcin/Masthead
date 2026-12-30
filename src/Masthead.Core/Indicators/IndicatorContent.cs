using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Indicators;

/// <param name="Caps">Caps Lock açık.</param>
/// <param name="Num">Num Lock açık.</param>
public readonly record struct LockKeys(bool Caps, bool Num);

/// <summary>Kısa süre görünen göstergeler; sayfaları yoktur.</summary>
public static class IndicatorContent
{
    public const string ModuleId = "indicators", BrightnessId = "brightness";

    /// <param name="before">Önceki durum; ilk okumada <c>null</c>.</param>
    public static IEnumerable<IslandContent> Locks(LockKeys? before, LockKeys now)
    {
        if (before is not { } old)
            yield break;
        if (old.Caps != now.Caps)
            yield return Lock("caps", "Caps Lock", now.Caps, "\uE752");
        if (old.Num != now.Num)
            yield return Lock("num", "Num Lock", now.Num, "\uE75F");
    }

    /// <param name="before">Önceki yüzde; ilk okumada <c>null</c>.</param>
    /// <returns>Değişiklik yoksa <c>null</c>.</returns>
    public static IslandContent? Brightness(int? before, int now) => before is null || before == now ? null
        : new IslandContent(BrightnessId, Phrases.Percent(now), Texts.Get("controls.brightness"),
            new IslandIcon(now <= 33 ? "\uEC8A" : "\uE706"), now / 100.0);

    private static IslandContent Lock(string id, string name, bool on, string glyph) => new(id, name, on ? Texts.Get("indicator.on") : Texts.Get("indicator.off"), new IslandIcon(glyph));
}
