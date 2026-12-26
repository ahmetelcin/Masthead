using System.Text.RegularExpressions;

namespace Masthead.Core.Clipboard;

/// <summary>
/// Kopyalanan yazıda kart numarası veya erişim anahtarı var mı? Yalnızca biçiminden tanınanlar bulunur;
/// sıradan bir şifre herhangi bir yazıdan ayırt edilemez.
/// </summary>
public static partial class ClipSecret
{
    /// <summary>Bilinen önekler: OpenAI/Anthropic, Stripe, GitHub, GitLab, AWS, Google, Slack, npm, Hugging Face; JWT ve özel anahtar dosyaları.</summary>
    [GeneratedRegex("""
        -----BEGIN\ [A-Z0-9 ]{0,30}PRIVATE\ KEY
        | (?<![A-Za-z0-9_-]) (?:
            sk-[A-Za-z0-9_-]{20}
          | [rs]k_live_[A-Za-z0-9]{16}
          | gh[pousr]_[A-Za-z0-9]{30}
          | github_pat_[A-Za-z0-9_]{30}
          | glpat-[A-Za-z0-9_-]{20}
          | A[KS]IA[A-Z0-9]{16}(?![A-Za-z0-9])
          | AIza[A-Za-z0-9_-]{35}
          | GOCSPX-[A-Za-z0-9_-]{20}
          | ya29\.[A-Za-z0-9_-]{20}
          | xox[abeoprs]-[A-Za-z0-9-]{20}
          | npm_[A-Za-z0-9]{36}
          | hf_[A-Za-z0-9]{30}
          | eyJ[A-Za-z0-9_-]{10,2000}\.eyJ[A-Za-z0-9_-]{10,8000}\.[A-Za-z0-9_-]{10}
        )
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex Key();

    /// <summary>Bitişik ya da dörderli (Amex'te 4-6-5) yazılmış 15-16 hane.</summary>
    [GeneratedRegex(@"(?<![0-9A-Za-z.,_-])(?:[0-9]{15,16}|[0-9]{4}([ -])[0-9]{4}\1[0-9]{4}\1[0-9]{4}|[0-9]{4}([ -])[0-9]{6}\2[0-9]{5})(?![0-9A-Za-z_]|[ .,-][0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex Card();

    public static bool IsIn(string text) => Key().IsMatch(text) || Card().Matches(text).Any(m => IsCard(m.Value));

    private static bool IsCard(string written)
    {
        int[] digits = [.. written.Where(char.IsAsciiDigit).Select(c => c - '0')];
        int four = digits[0] * 1000 + digits[1] * 100 + digits[2] * 10 + digits[3];
        // Visa, Mastercard, Discover, Troy; 15 haneli Amex.
        bool known = digits.Length == 16
            ? four / 1000 == 4 || four / 100 is >= 51 and <= 55 || four is >= 2221 and <= 2720 || four == 6011 || four / 100 == 65 || four == 9792
            : four / 100 is 34 or 37;
        // Son hane ötekilerin denetimidir (Luhn).
        int sum = digits.Reverse().Select((d, i) => i % 2 == 0 ? d : d * 2 > 9 ? d * 2 - 9 : d * 2).Sum();
        return known && sum % 10 == 0;
    }
}
