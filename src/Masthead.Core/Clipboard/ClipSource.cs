using System.Text;

namespace Masthead.Core.Clipboard;

/// <summary>
/// Kopyanın şifre yöneticisinden veya tarayıcı eklentisinden gelip gelmediği. Eklentiler "bunu kaydetme" işaretini koyamaz,
/// uygulamalarda da seçip Ctrl+C yapınca işaret olmaz. Hangi eklenti olduğu her tarayıcıda bilinmediği için hepsi atlanır.
/// </summary>
public static class ClipSource
{
    /// <summary>Chrome, Edge ve benzerlerinin panoya yazdığı, kopyalanan sayfanın adresi.</summary>
    public const string UrlFormat = "Chromium internal source URL";

    /// <summary>Firefox ve türevlerinin sayfa dışına açtığı pencerelerin türü; eklentininki de budur.</summary>
    public const string PanelClass = "MozillaDropShadowWindowClass";

    /// <summary>İpucu ve küçük kutular eklenti penceresinden küçüktür.</summary>
    private const int MinPanelSide = 250;

    /// <summary>Program adında geçenler; boşluklar sayılmaz.</summary>
    private static readonly string[] PasswordManagers = ["bitwarden", "1password", "keepass", "protonpass", "lastpass", "dashlane", "enpass", "nordpass", "roboform", "keeperpassword"];

    public static bool IsPasswordManager(string program)
    {
        string name = program.Replace(" ", "", StringComparison.Ordinal);
        return PasswordManagers.Any(p => name.Contains(p, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsExtension(ReadOnlySpan<byte> url)
    {
        string text = Encoding.UTF8.GetString(url);
        int end = text.IndexOf("://", StringComparison.Ordinal);
        return end > 0 && text[..end].EndsWith("-extension", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsExtensionPanel(int width, int height) => width >= MinPanelSide && height >= MinPanelSide;
}
