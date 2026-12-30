namespace Masthead.Core.Display;

public enum ScreenMode { Primary, Mouse, Chosen, All }

/// <summary>Adanın öteki ekrana geçişi.</summary>
public enum FollowSpeed
{
    /// <summary>Fare yeni ekranda biraz kalınca, kayarak.</summary>
    Calm,
    /// <summary>Kısa bekler, hızlı kayar.</summary>
    Fast,
    /// <summary>Beklemez, kaymaz.</summary>
    Instant,
}

/// <summary>Adanın duracağı ekran.</summary>
/// <param name="Id">Yalnızca <see cref="ScreenMode.Chosen"/> için: seçilen ekranın kimliği.</param>
public sealed record ScreenChoice(ScreenMode Mode, string? Id = null)
{
    public static ScreenChoice Default { get; } = new(ScreenMode.Primary);

    /// <summary>Tam ekran bir program adayı gizleyecekse ada öteki ekrana geçer. <see cref="ScreenMode.All"/> için anlamsızdır.</summary>
    public bool Fallback { get; init; }

    public FollowSpeed Speed { get; init; } = FollowSpeed.Fast;

    /// <summary>Seçilen ekran bağlı değilse ada ana ekranda durur, bağlanınca döner.</summary>
    /// <param name="screens">Bağlı ekranlar.</param>
    /// <param name="current">Adanın o an durduğu ekran; fare hiçbir ekranda bulunamazsa orada kalır.</param>
    /// <param name="blocked">Tam ekran program olan ekranların kimlikleri.</param>
    /// <returns>Ana ekran önde; ekran yoksa boş.</returns>
    public IReadOnlyList<ScreenInfo> Pick(IReadOnlyList<ScreenInfo> screens, (int X, int Y) mouse, string? current = null, IReadOnlySet<string>? blocked = null)
    {
        if ((screens.FirstOrDefault(s => s.IsPrimary) ?? screens.FirstOrDefault()) is not { } primary)
            return [];
        bool Blocked(ScreenInfo s) => blocked?.Contains(s.Id) == true;
        var picked = Choose(screens, primary, mouse, current);
        if (!Fallback || Mode == ScreenMode.All || !Blocked(picked[0]))
            return picked;
        // Zaten geçtiği ekranda kalır, ikiden çok ekranda gezinmez.
        var free = screens.Where(s => !Blocked(s)).OrderByDescending(s => s.Id == current).ThenByDescending(s => s.IsPrimary).FirstOrDefault();
        return free is null ? picked : [free];
    }

    /// <summary>Tam ekran program olmasa adanın duracağı ekran; bütün ekranlardaysa ana ekran.</summary>
    public ScreenInfo? Home(IReadOnlyList<ScreenInfo> screens, (int X, int Y) mouse, string? current = null) =>
        (screens.FirstOrDefault(s => s.IsPrimary) ?? screens.FirstOrDefault()) is { } primary ? Choose(screens, primary, mouse, current)[0] : null;

    private IReadOnlyList<ScreenInfo> Choose(IReadOnlyList<ScreenInfo> screens, ScreenInfo primary, (int X, int Y) mouse, string? current)
    {
        return Mode switch
        {
            // Yansıtılan ekranlar aynı yerdedir; iki ada üst üste binmesin.
            ScreenMode.All => [.. screens.OrderByDescending(s => s == primary).DistinctBy(s => s.Bounds)],
            ScreenMode.Chosen => [screens.FirstOrDefault(s => s.Id == Id) ?? primary],
            ScreenMode.Mouse => [screens.FirstOrDefault(s => s.Bounds.Contains(mouse.X, mouse.Y)) ?? screens.FirstOrDefault(s => s.Id == current) ?? primary],
            _ => [primary],
        };
    }
}
