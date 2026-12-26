using System.Text.RegularExpressions;

namespace DynamicBaba.Core.Notifications;

/// <summary>Mesajdaki doğrulama kodunu bulur.</summary>
public static partial class OneTimeCode
{
    /// <returns>Kodun kendisi; mesaj koddan söz etmiyorsa <c>null</c>.</returns>
    public static string? Find(string text)
    {
        if (!Hint().IsMatch(text))
            return null;
        var match = Digits().Match(text);
        return match.Success ? string.Concat(match.Value.Where(char.IsAsciiDigit)) : null;
    }

    [GeneratedRegex(@"\b(kod|kodu|kodun|kodunuz|kodunu|şifre|şifreniz|şifresi|parola|parolanız|code|passcode|otp|pin)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Hint();

    // Tutar, saat, tarih ve telefon parçaları kod değildir.
    [GeneratedRegex(@"(?<![\d.,:/+*-])(?<!\d )(\d{3}[ -]\d{3}|\d{4,8})(?![\d:/*-]|[.,]\d| ?(TL|₺|\$|€)| \d)", RegexOptions.CultureInvariant)]
    private static partial Regex Digits();
}
