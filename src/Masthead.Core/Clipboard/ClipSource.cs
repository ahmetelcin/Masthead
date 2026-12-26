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

    /// <summary>Başlangıçta listede olan şifre yöneticileri.</summary>
    public static IReadOnlyList<string> DefaultPrograms { get; } =
        ["1Password", "Bitwarden", "KeePass", "KeePassXC", "Dashlane", "Enpass", "Keeper Password Manager", "LastPass", "NordPass", "Proton Pass", "RoboForm"];

    /// <summary>Windows'un kendi parçaları; penceresi olsa da listeye önerilmez.</summary>
    public static IReadOnlyList<string> WindowsParts { get; } = ["ApplicationFrameHost", "explorer", "ShellExperienceHost", "SystemSettings", "Taskmgr", "TextInputHost"];

    /// <param name="program">Sürecin adı, uzantısız.</param>
    /// <returns>Adı listedekilerden biriyle başlıyor; yardımcı süreçler de sayılsın diye (<c>1Password-Helper</c>).</returns>
    public static bool IsListed(string program, IReadOnlyList<string> programs)
    {
        string name = Plain(program);
        return programs.Any(p => Plain(p) is { Length: > 0 } listed
            // Kısa adla başlayan ilgisiz program çoktur.
            && (listed.Length < 4 ? name.Equals(listed, StringComparison.OrdinalIgnoreCase) : name.StartsWith(listed, StringComparison.OrdinalIgnoreCase)));
    }

    private static string Plain(string program) => program.Replace(" ", "", StringComparison.Ordinal);

    public static bool IsExtension(ReadOnlySpan<byte> url)
    {
        string text = Encoding.UTF8.GetString(url);
        int end = text.IndexOf("://", StringComparison.Ordinal);
        return end > 0 && text[..end].EndsWith("-extension", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsExtensionPanel(int width, int height) => width >= MinPanelSide && height >= MinPanelSide;
}
