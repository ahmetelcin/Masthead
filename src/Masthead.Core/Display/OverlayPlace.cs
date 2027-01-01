namespace Masthead.Core.Display;

public enum OverlayPosition { TopLeft, Top, TopRight, Left, Right, BottomLeft, Bottom, BottomRight }

public enum OverlayScreen
{
    /// <summary>Tam ekran programın olduğu; yoksa adanın durduğu ekran.</summary>
    Game,
    /// <summary>Oyunun olmadığı ekran; tek ekran varsa o.</summary>
    Other,
    Chosen,
}

/// <summary>Kullanıcının bir katman için seçtiği yer.</summary>
/// <param name="Id">Yalnızca <see cref="OverlayScreen.Chosen"/> için: ekranın kimliği.</param>
public sealed record OverlayPlace(OverlayScreen Screen = OverlayScreen.Game, OverlayPosition Position = OverlayPosition.TopLeft, string? Id = null)
{
    /// <param name="blocked">Tam ekran program olan ekranların kimlikleri.</param>
    /// <param name="home">Oyun olmasa adanın duracağı ekran.</param>
    /// <returns>Ekran yoksa <c>null</c>.</returns>
    public ScreenInfo? Pick(IReadOnlyList<ScreenInfo> screens, IReadOnlySet<string> blocked, string? home)
    {
        var game = screens.Where(s => blocked.Contains(s.Id)).OrderByDescending(s => s.Id == home).ThenByDescending(s => s.IsPrimary).FirstOrDefault()
            ?? screens.FirstOrDefault(s => s.Id == home) ?? screens.FirstOrDefault(s => s.IsPrimary) ?? screens.FirstOrDefault();
        return Screen switch
        {
            OverlayScreen.Other => screens.Where(s => s != game).OrderBy(s => blocked.Contains(s.Id)).ThenByDescending(s => s.IsPrimary).FirstOrDefault() ?? game,
            // Çıkarılmış ekranın katmanı oyunun ekranına gelir.
            OverlayScreen.Chosen => screens.FirstOrDefault(s => s.Id == Id) ?? game,
            _ => game,
        };
    }

    /// <summary>Aynı yerdeki katmanlar üst üste binmez, alt alta dizilir.</summary>
    /// <param name="area">Ekranın kullanılabilir yeri (fiziksel piksel).</param>
    /// <param name="sizes">Fiziksel piksel.</param>
    /// <param name="top">Üst ortada adanın kapladığı yükseklik.</param>
    public static IReadOnlyList<PixelRect> Stack(PixelRect area, OverlayPosition position, IReadOnlyList<(int Width, int Height)> sizes, int margin, int gap, int top)
    {
        int total = sizes.Sum(s => s.Height) + gap * Math.Max(0, sizes.Count - 1);
        int y = position switch
        {
            OverlayPosition.Top => area.Top + margin + top,
            OverlayPosition.TopLeft or OverlayPosition.TopRight => area.Top + margin,
            OverlayPosition.Left or OverlayPosition.Right => area.Top + (area.Height - total) / 2,
            _ => area.Bottom - margin - total,
        };
        // Sığmayanların başı görünsün.
        y = Math.Max(y, area.Top + margin);
        var placed = new List<PixelRect>(sizes.Count);
        foreach (var (width, height) in sizes)
        {
            int x = position switch
            {
                OverlayPosition.TopLeft or OverlayPosition.Left or OverlayPosition.BottomLeft => area.Left + margin,
                OverlayPosition.TopRight or OverlayPosition.Right or OverlayPosition.BottomRight => area.Right - margin - width,
                _ => area.Left + (area.Width - width) / 2,
            };
            placed.Add(new PixelRect(x, y, x + width, y + height));
            y += height + gap;
        }
        return placed;
    }
}
