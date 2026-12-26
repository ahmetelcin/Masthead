using System.Globalization;

namespace Masthead.Core.Languages;

/// <summary>
/// Arayüzün dili. Açılışta bir kez, hiçbir metin okunmadan önce seçilir; değişiklik yeniden başlatınca geçerli olur.
/// </summary>
public static class Language
{
    /// <summary>Çevirisi olmayan dilde ve eksik kalan metinde kullanılan.</summary>
    public const string Fallback = "en";

    public static string Code { get; private set; } = Fallback;

    /// <summary>Ay ve gün adlarıyla sayılar için. Teknik metinlerde kullanılmaz.</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Her dil dosyası kendini listeye ekler; adı kendi dilindedir.</summary>
    public static IReadOnlyList<(string Code, string Name)> All { get; } =
        [.. Texts.Set.Codes.Select(code => (code, Texts.Set.Read(code).GetValueOrDefault("language.name", code)))];

    private static CultureInfo _display = CultureInfo.GetCultureInfo("en-US");

    /// <param name="code">Kullanıcının seçtiği.</param>
    /// <param name="display">Windows'un arayüz dili.</param>
    /// <param name="region">Windows'un bölge biçimi; dille uyuşuyorsa tarihler ona göre yazılır.</param>
    public static void Use(string? code, CultureInfo display, CultureInfo region)
    {
        _display = display;
        Code = Resolve(code);
        Culture = region.TwoLetterISOLanguageName == Code ? region : display.TwoLetterISOLanguageName == Code ? display : CultureInfo.CreateSpecificCulture(Code);
    }

    /// <returns>Seçim <c>null</c> ise veya tanınmıyorsa Windows'un dili; onun da çevirisi yoksa İngilizce.</returns>
    public static string Resolve(string? code) =>
        new[] { code, _display.TwoLetterISOLanguageName, Fallback }.First(c => All.Any(l => l.Code == c))!;
}
