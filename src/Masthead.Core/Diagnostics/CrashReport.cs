using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Masthead.Core.Diagnostics;

/// <summary>
/// Kullanıcının GitHub'da kendisinin gönderdiği çökme raporu. Yalnızca sürümler, hata türleri ve kod adları vardır.
/// Hata iletileri dosya adı, pano ya da bildirim metni taşıyabildiği için hiç alınmaz.
/// </summary>
/// <param name="Title">Tek satır.</param>
public sealed record CrashReport(string Title, string Text)
{
    /// <summary>Daha uzun adresler kimi tarayıcıda açılmaz. Rapor buna sığacak kadar tutulur; görünen, gidenin aynısıdır.</summary>
    public const int MaxAddress = 2000;

    private const string Form = "https://github.com/ahmetelcin/Masthead/issues/new";

    // Kod bloğu olmazsa GitHub <> içindeki adları HTML sanıp siler.
    public Uri Address => new($"{Form}?title={Uri.EscapeDataString(Title)}&body={Uri.EscapeDataString($"```\n{Text}```")}");

    public static CrashReport Create(Exception error, string version, Version windows)
    {
        while (error is AggregateException { InnerException: { } inner })
            error = inner;
        string title = $"Crash: {error.GetType().Name}";
        var text = new StringBuilder(string.Create(CultureInfo.InvariantCulture,
            $"Masthead {version}, Windows {windows}, .NET {Environment.Version}\n"));
        foreach (string line in Lines(error))
        {
            int before = text.Length;
            text.Append(line).Append('\n');
            if (new CrashReport(title, text.ToString()).Address.AbsoluteUri.Length <= MaxAddress)
                continue;
            text.Length = before;
            break;
        }
        return new(title, text.ToString());
    }

    private static IEnumerable<string> Lines(Exception error)
    {
        for (Exception? e = error; e is not null; e = e.InnerException)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"\n{e.GetType().FullName} 0x{e.HResult:X8}");
            // Satır numarası için dosya bilgisi okunur; dosyanın yolu yazılmaz.
            foreach (var frame in new StackTrace(e, fNeedFileInfo: true).GetFrames())
            {
                if (frame.GetMethod() is not { } method)
                    continue;
                int line = frame.GetFileLineNumber();
                yield return $"  {method.DeclaringType?.FullName}.{method.Name}" + (line > 0 ? string.Create(CultureInfo.InvariantCulture, $":{line}") : "");
            }
        }
    }

    /// <summary>Dosya biçimi: ilk satır başlık.</summary>
    public string Serialize() => $"{Title}\n{Text}";

    public static CrashReport? Parse(string saved) => saved.IndexOf('\n', StringComparison.Ordinal) is > 0 and var end && new CrashReport(saved[..end], saved[(end + 1)..]) is { } report
        && report.Address.AbsoluteUri.Length <= MaxAddress ? report : null;
}
