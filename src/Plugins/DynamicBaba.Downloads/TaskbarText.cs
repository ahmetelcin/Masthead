using System.Text.RegularExpressions;

namespace DynamicBaba.Downloads;

/// <summary>Görev çubuğu düğmesinin erişilebilirlik bilgisinden program.</summary>
public static partial class TaskbarText
{
    /// <summary>"Unreal Editor - 1 çalışan pencere" → "Unreal Editor". Sonek Windows'un diline göre değişir.</summary>
    public static string Name(string label) => Suffix().Replace(label, "") is { Length: > 0 } name ? name : label;

    /// <summary>"Appid: {klasör kimliği}\Uygulama\x.exe" → klasör kimliği ve yolun kalanı.</summary>
    /// <returns>Mağaza uygulaması gibi yolu olmayanlarda <c>null</c>.</returns>
    public static (Guid? Folder, string Path)? Program(string automationId)
    {
        string id = Prefix().Replace(automationId, "");
        if (!id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return null;
        if (id.Length > 39 && id[0] == '{' && id[38] == '\\' && Guid.TryParse(id[..38], out var folder))
            return (folder, id[39..]);
        return id.Length > 3 && id[1] == ':' ? (null, id) : null;
    }

    [GeneratedRegex(@" - \d+ [^-]*$")]
    private static partial Regex Suffix();

    [GeneratedRegex("^Appid: ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Prefix();
}
