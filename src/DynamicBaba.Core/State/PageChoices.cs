using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.State;

public enum PageMenu
{
    /// <summary>Fare gelince açılan, tekerlekle gezilen küçük ada.</summary>
    Small,
    /// <summary>Ev simgesiyle açılan menü; tiksizler ok tuşunun arkasındadır.</summary>
    Big,
}

/// <summary>Hangi sayfanın hangi menüde görüneceği. Gizliler tutulur ki sonradan eklenen programlar görünür gelsin.</summary>
public sealed record PageChoices(IReadOnlyList<ContentKey> HiddenInSmall, IReadOnlyList<ContentKey> HiddenInBig)
{
    public static PageChoices Default { get; } = new([], []);

    public bool Shows(PageMenu menu, ContentKey page) => !Hidden(menu).Contains(page);

    public PageChoices Set(PageMenu menu, ContentKey page, bool shown)
    {
        if (shown == Shows(menu, page))
            return this;
        ContentKey[] next = shown ? [.. Hidden(menu).Where(k => k != page)] : [.. Hidden(menu), page];
        return menu == PageMenu.Small ? this with { HiddenInSmall = next } : this with { HiddenInBig = next };
    }

    private IReadOnlyList<ContentKey> Hidden(PageMenu menu) => menu == PageMenu.Small ? HiddenInSmall : HiddenInBig;
}
