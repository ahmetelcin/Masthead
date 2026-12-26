using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.State;

/// <summary>Adanın o an kullandığı iki renk.</summary>
/// <param name="Surface">Zeminin üstü; alta doğru koyulaşır.</param>
/// <param name="Accent">Çubuklar, noktalar ve seçili düğmeler.</param>
public readonly record struct IslandTint(Rgb Surface, Rgb Accent);

public enum IslandOpacity { Solid, Light, Clear }

public enum IslandCorners { Round, Medium, Sharp }

/// <summary>Hazır renkler. Zemin hep çok koyudur: yazılar beyazdır.</summary>
public sealed record ThemeColors(string Id, Func<string> GetName, IslandTint Colors)
{
    public const string DefaultId = "classic", WindowsId = "windows";

    /// <summary>Windows'un vurgu rengi; uygulama okur ve değişince yeniler.</summary>
    public static Rgb WindowsAccent { get; set; } = new(0x4C, 0xC2, 0xFF);

    /// <summary>Liste dil seçilmeden önce kurulur; ad ancak gösterilirken okunur.</summary>
    public string Name => GetName();

    public IslandTint Tint => Id == WindowsId ? Colors with { Accent = WindowsAccent } : Colors;

    private static readonly Rgb White = new(255, 255, 255);

    public static IReadOnlyList<ThemeColors> All { get; } =
    [
        new(DefaultId, () => Texts.Get("theme.classic"), new(new(0x17, 0x17, 0x1A), White)),
        new(WindowsId, () => "Windows", new(new(0x20, 0x20, 0x20), White)),
        new("black", () => Texts.Get("theme.black"), new(new(0, 0, 0), White)),
        From("ocean", () => Texts.Get("theme.ocean"), 208, 0.6),
        From("forest", () => Texts.Get("theme.forest"), 145, 0.5),
        From("sunset", () => Texts.Get("theme.sunset"), 22, 0.6),
        From("rose", () => Texts.Get("theme.rose"), 340, 0.5),
        From("violet", () => Texts.Get("theme.violet"), 265, 0.5),
    ];

    /// <summary>Şarkı renkleriyle aynı koyuluk ve açıklıkta.</summary>
    private static ThemeColors From(string id, Func<string> name, double hue, double saturation) => new(id, name, new CoverColor(hue, saturation).Tint);
}

/// <summary>Görünüm seçimleri. Birbirinden bağımsızdır: saydamlık ve köşeler, renk temadan da şarkıdan da gelse geçerlidir.</summary>
/// <param name="Theme">Tanınmayan tema ilk temadır.</param>
public sealed record IslandLook(string Theme = ThemeColors.DefaultId)
{
    /// <summary>Şarkı varken temanın yerine kapağın rengi kullanılır.</summary>
    public bool SongColor { get; init; } = true;

    public IslandOpacity Opacity { get; init; }

    public IslandCorners Corners { get; init; }

    public double Alpha => Opacity switch { IslandOpacity.Light => 0.85, IslandOpacity.Clear => 0.55, _ => 1 };

    public double Radius => Corners switch { IslandCorners.Medium => 16, IslandCorners.Sharp => 8, _ => 26 };

    /// <param name="cover">Şarkının rengi; şarkı yoksa veya kapağı renksizse <c>null</c>.</param>
    public IslandTint Tint(CoverColor? cover) => SongColor && cover is { } song ? song.Tint
        : (ThemeColors.All.FirstOrDefault(t => t.Id == Theme) ?? ThemeColors.All[0]).Tint;
}
