using System.Text.RegularExpressions;

namespace Masthead.Core.Clipboard;

/// <summary>
/// Şifreye benzeyen kopya: boşluksuz tek parça, 8-64 karakter ve küçük harf, büyük harf, rakam, işaretten en az üçü.
/// Yanılabilir; bu yüzden silinmez, gizlenir ve kullanıcı isterse tutar.
/// </summary>
public static partial class ClipSuspect
{
    private const int MinLength = 8, MaxLength = 64;

    /// <summary>Adres, dosya yolu, e-posta, GUID, özet, renk, tarih, sürüm, ölçü ve sonunda noktalama olan sözcük.</summary>
    [GeneratedRegex("""
        ^(?:
            [a-z][a-z0-9+.-]{1,20}://.*
          | (?:mailto|tel|data|urn|magnet|spotify|steam|javascript):.*
          | www\..*
          | [a-z0-9-]+(?:\.[a-z0-9-]+)+(?::[0-9]+)?/.*
          | [^@\s]+@[^@\s]+\.[a-z]{2,}
          | (?:[a-z]:[\\/]|\\\\|~?/|\.{1,2}[\\/]|%[a-z]+%|\$env:|HK(?:EY_|LM|CU|CR)).*
          | \{?[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\}?
          | (?:0x|sha[0-9]+:|md5:)[0-9a-f]+ | [0-9a-f]{2}(?:[:-][0-9a-f]{2}){5,31} | sha(?:256|384|512)-.*
          | \#[0-9a-f]{3,8};? | (?:rgb|hsl)a?\(.*
          | [0-9]{4}-?[0-9]{2}-?[0-9]{2}[T_]?[0-9:.+-]*Z?
          | [€$₺£]?[0-9.,:x×/%+*()@-]+(?:TL|TRY|USD|EUR|GBP|[KMGT]i?B|[KMGT]bps|[kKMG]?Hz|k?Wh?|k?m²?|k?g|°[CF]|px|ms|dpi|p|K)?(?:/[a-z]{1,3})?
          | v?[0-9]+(?:\.[0-9]+){1,4}(?:[-+.][a-z0-9.]+)*
          | \p{L}+[.,!?:;…)"'’]{1,3}
          | ["'“(]\p{L}+["'”)]?[.,!?]?
        )$
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Known();

    /// <summary>Yalnızca kodda yan yana gelen işaretler.</summary>
    [GeneratedRegex(@"=>|==|!=|&&|\|\||::|->|\(\)|</|/>|\[\]|\+=|\?\.|^</?[a-zA-Z]", RegexOptions.CultureInvariant)]
    private static partial Regex CodeSign();

    [GeneratedRegex(@"\p{Lu}?\p{Ll}+|\p{Lu}+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    [GeneratedRegex(@"[0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Numbers();

    public static bool IsIn(string text)
    {
        var part = text.AsSpan().Trim();
        if (part.Length is < MinLength or > MaxLength || part.ContainsAny(" \t\r\n\u00A0"))
            return false;
        string one = part.ToString();
        int kinds = (one.Any(char.IsLower) ? 1 : 0) + (one.Any(char.IsUpper) ? 1 : 0) + (one.Any(char.IsAsciiDigit) ? 1 : 0)
            + (one.Any(c => !char.IsLetterOrDigit(c)) ? 1 : 0);
        return kinds >= 3 && !Known().IsMatch(one) && !CodeSign().IsMatch(one) && !IsName(one);
    }

    /// <summary>
    /// Kod adı, dosya adı veya etiket: sözcüklerden oluşur (<c>getUserById2</c>, <c>MAX_SIZE_8K</c>, <c>Rapor_Son-2.pdf</c>).
    /// Rastgele yazıda harfler kısa kısa bölünür, ünlü azdır.
    /// </summary>
    private static bool IsName(string text)
    {
        const string joins = "._-:/\\()[]<>{}=,;\"'#+", vowels = "aeiouy\u0131\u00F6\u00FC\u00E2\u00EE\u00FB";
        string body = text[0] is '@' or '$' ? text[1..] : text;
        if (body.Any(c => !char.IsLetterOrDigit(c) && !joins.Contains(c, StringComparison.Ordinal)))
            return false;
        var words = Words().Matches(body);
        int letters = words.Sum(w => w.Length), numbers = Numbers().Count(body), pieces = 1 + body.Count(c => !char.IsLetterOrDigit(c));
        // "TR-2026-000123", "A4_1241602": numaralı etiket.
        bool label = words.Count == 1 && pieces <= 3 || body.Split(joins.ToCharArray()).All(p => p.All(char.IsLetter) || p.All(char.IsAsciiDigit));
        if (words.Count == 0 || letters < 2.2 * words.Count && !label || numbers > 1 + pieces)
            return false;
        return letters < 10 || body.Count(c => vowels.Contains(char.ToLowerInvariant(c), StringComparison.Ordinal)) >= 0.15 * letters;
    }
}
