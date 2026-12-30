using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Masthead.Core.Clipboard;

/// <summary>
/// Kesin biçimler: önekinden veya kontrol basamağından tanınan gizli bilgiler. Desenler bu proje için yazıldı,
/// önekler üreticilerin belgelerindendir. Uzunluklar değişebildiği için alt sınırlar gerçeğinden kısadır.
/// </summary>
public static partial class ClipSecret
{
    [GeneratedRegex(@"-----BEGIN [A-Z0-9 ]{0,30}PRIVATE KEY|PuTTY-User-Key-File-[0-9]|AGE-SECRET-KEY-1", RegexOptions.CultureInvariant)]
    private static partial Regex PrivateKey();

    [GeneratedRegex(@"(?<![A-Za-z0-9_-])eyJ[A-Za-z0-9_-]{8,4000}\.eyJ[A-Za-z0-9_-]{8,16000}\.[A-Za-z0-9_-]{8}", RegexOptions.CultureInvariant)]
    private static partial Regex Jwt();

    [GeneratedRegex(@"otpauth(?:-migration)?://", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex OneTimeCode();

    /// <summary><c>şema://ad:şifre@sunucu</c> ve <c>?token=…</c>. Yer tutucular (<c>&lt;şifre&gt;</c>, <c>$PASS</c>) sayılmaz.</summary>
    [GeneratedRegex("""
        (?<![a-z0-9+.-])[a-z][a-z0-9+.-]{1,20}://[^\s/:@?\#]{0,200}:(?![<{$%*])[^\s/@]{1,200}@[^\s/]
        | [?&](?:pass(?:word|wd)?|pwd|secret|client_secret|token|(?:access|refresh|id|auth)_token|api_?key|X-Amz-Signature)=(?![<{$%*])[^\s&\#]{4}
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex UrlPassword();

    [GeneratedRegex("""
        (?<![A-Za-z0-9_-]) (?:
            sk-(?:proj|ant|svcacct|admin|or)-[A-Za-z0-9_-]{10}
          | sk-[A-Za-z0-9]{20}
          | [rs]k_(?:live|test)_[A-Za-z0-9]{10}
          | whsec_[A-Za-z0-9+/]{10}
          | gh[ousr]_[A-Za-z0-9]{10}
          | github_pat_[A-Za-z0-9_]{10}
          | gl(?:pat|ptt|dt|rt|cbt|soat)-[A-Za-z0-9_-]{10}
          | A[KS]IA[A-Z0-9]{12}
          | AIza[A-Za-z0-9_-]{20}
          | GOCSPX-[A-Za-z0-9_-]{10}
          | ya29\.[A-Za-z0-9_-]{10}
          | xox[abeoprs]-[A-Za-z0-9-]{10}
          | xapp-[0-9]-[A-Z0-9]{5}
          | npm_[A-Za-z0-9]{20}
          | pypi-AgE[A-Za-z0-9_-]{10}
          | hf_[A-Za-z0-9]{20}
          | dop_v1_[a-f0-9]{10}
          | dckr_pat_[A-Za-z0-9_-]{10}
          | shp(?:at|ca|pa|ss)_[a-fA-F0-9]{10}
          | sb_secret_[A-Za-z0-9_-]{10}
          | sbp_[a-f0-9]{20}
          | gsk_[A-Za-z0-9]{20}
          | xai-[A-Za-z0-9]{20}
          | pplx-[A-Za-z0-9]{20}
          | ntn_[A-Za-z0-9]{20}
          | lin_api_[A-Za-z0-9]{20}
          | vc[kpiar]_[A-Za-z0-9]{20}
          | re_[A-Za-z0-9]{8}_[A-Za-z0-9]{16}
          | r8_[A-Za-z0-9]{20}
          | PMAK-[a-f0-9]{20}
          | SG\.[A-Za-z0-9_-]{10,60}\.[A-Za-z0-9_-]{10}
          | [0-9]{8,10}:AA[A-Za-z0-9_-]{25}
        )
        | [Aa]uthorization["']?\s{0,3}:\s{0,3}["']?(?:[Bb]earer|[Bb]asic)[ ]{1,3}(?=[A-Za-z._~+/=-]{0,200}[0-9])[A-Za-z0-9._~+/=-]{12}
        | AccountKey=[A-Za-z0-9+/]{20}
        | hooks\.slack\.com/services/T[A-Z0-9]{5}
        | discord(?:app)?\.com/api/webhooks/[0-9]{10}
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex AccessKey();

    [GeneratedRegex(@"(?<![A-Za-z0-9_-])ghp_([A-Za-z0-9]{20,255})(?![A-Za-z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex GitHub();

    /// <summary>Bitişik ya da dörderli (Amex'te 4-6-5) yazılmış 15-16 hane.</summary>
    [GeneratedRegex(@"(?<![0-9A-Za-z.,_-])(?:[0-9]{15,16}|[0-9]{4}([ -])[0-9]{4}\1[0-9]{4}\1[0-9]{4}|[0-9]{4}([ -])[0-9]{6}\2[0-9]{5})(?![0-9A-Za-z_]|[ .,-][0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex Card();

    [GeneratedRegex(@"(?<![A-Za-z0-9])[A-Za-z]{2}[0-9]{2}(?=[ ]?[A-Za-z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex IbanStart();

    [GeneratedRegex(@"(?<![0-9A-Za-z.,_+-])[1-9][0-9]{10}(?![0-9A-Za-z_]|[.,-][0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex Identity();

    /// <summary>Ülkenin IBAN uzunluğu.</summary>
    private static readonly Dictionary<string, int> IbanLengths = (
        "AD24 AE23 AL28 AT20 AZ28 BA20 BE16 BG22 BH22 BR29 BY28 CH21 CR22 CY28 CZ24 DE22 DK18 DO28 EE20 EG29 ES24 FI18 FO18 FR27 GB22 GE22 "
        + "GI23 GL18 GR27 GT28 HR21 HU28 IE22 IL23 IQ23 IS26 IT27 JO30 KW30 KZ20 LB28 LC32 LI21 LT20 LU20 LV21 LY25 MC27 MD24 ME22 MK19 MR27 "
        + "MT31 MU30 NL18 NO15 PK24 PL28 PS29 PT25 QA29 RO24 RS22 SA24 SC31 SE24 SI19 SK24 SM27 ST25 SV28 TL23 TN24 TR26 UA29 VA22 VG24 XK20")
        .Split(' ').ToDictionary(c => c[..2], c => int.Parse(c.AsSpan(2), CultureInfo.InvariantCulture));

    /// <returns>Eşleşen kuralın adı; günlüğe yalnızca bu yazılır. Yoksa <c>null</c>.</returns>
    public static string? Find(string text) =>
        PrivateKey().IsMatch(text) ? "private-key"
        : Jwt().IsMatch(text) ? "jwt"
        : OneTimeCode().IsMatch(text) ? "otpauth"
        : UrlPassword().IsMatch(text) ? "url-password"
        : AccessKey().IsMatch(text) || GitHub().Matches(text).Any(m => IsGitHub(m.Groups[1].Value)) ? "access-key"
        : Card().Matches(text).Any(m => IsCard(m.Value)) ? "card"
        : IbanStart().Matches(text).Any(m => IsIban(text, m.Index)) ? "iban"
        : Identity().Matches(text).Any(m => IsIdentity(m.Value)) ? "identity"
        : null;

    /// <summary>
    /// Klasik jeton 30 rastgele karakter ve onların CRC32'sidir (62'lik, 6 hane). Tutmazsa jeton değildir; başka uzunluktaysa
    /// biçim değişmiş demektir, öneke güvenilir.
    /// </summary>
    private static bool IsGitHub(string token) => token.Length != 36 || GitHubSum(token[..30]) == token[30..];

    public static string GitHubSum(string random)
    {
        const string digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
        uint crc = uint.MaxValue;
        foreach (char c in random)
        {
            crc ^= c;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
        }
        crc = ~crc;
        Span<char> sum = stackalloc char[6];
        for (int i = sum.Length - 1; i >= 0; i--, crc /= 62)
            sum[i] = digits[(int)(crc % 62)];
        return new string(sum);
    }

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

    /// <summary>Boşluklu da yazılır; ülkenin uzunluğu kadar okunur, 97'ye göre kalanı 1 olmalıdır.</summary>
    private static bool IsIban(string text, int start)
    {
        if (!IbanLengths.TryGetValue(text.Substring(start, 2).ToUpperInvariant(), out int length))
            return false;
        Span<char> iban = stackalloc char[length];
        int count = 0, at = start;
        for (; at < text.Length && count < length; at++)
        {
            if (char.IsAsciiLetterOrDigit(text[at]))
                iban[count++] = char.ToUpperInvariant(text[at]);
            else if (text[at] != ' ' || text[at - 1] == ' ')
                return false;
        }
        if (count < length || at < text.Length && char.IsAsciiLetterOrDigit(text[at]))
            return false;
        BigInteger value = 0;
        for (int i = 0; i < length; i++)
        {
            char c = iban[(i + 4) % length];
            value = char.IsAsciiDigit(c) ? value * 10 + (c - '0') : value * 100 + (c - 'A' + 10);
        }
        return value % 97 == 1;
    }

    /// <summary>TC kimlik numarasının son iki hanesi öncekilerden hesaplanır.</summary>
    private static bool IsIdentity(string written)
    {
        int[] d = [.. written.Select(c => c - '0')];
        int odd = d[0] + d[2] + d[4] + d[6] + d[8], even = d[1] + d[3] + d[5] + d[7];
        return ((odd * 7 - even) % 10 + 10) % 10 == d[9] && d.Take(10).Sum() % 10 == d[10];
    }
}
