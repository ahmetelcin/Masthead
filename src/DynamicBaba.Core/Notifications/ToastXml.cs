using System.Xml;
using System.Xml.Linq;

namespace DynamicBaba.Core.Notifications;

public enum ToastActivation
{
    /// <summary>Uygulamanın kendisine iletilir.</summary>
    App,
    /// <summary>Bir adres açılır.</summary>
    Uri,
}

/// <param name="Label">Düğmenin adı; bildirimin kendisine tıklamada boştur.</param>
public sealed record ToastTarget(string Label, ToastActivation Activation, string Argument);

/// <summary>Bildirimin kendi tanımındaki tıklama hedefi ve düğmeler.</summary>
public sealed record ToastXml(ToastTarget? Launch, IReadOnlyList<ToastTarget> Buttons)
{
    public static ToastXml Empty { get; } = new(null, []);

    /// <summary>Asla hata fırlatmaz; basılamayacak düğmeleri atlar.</summary>
    public static ToastXml Parse(string xml)
    {
        XElement? root;
        try
        {
            // Varsayılan okuyucu DTD kabul etmez.
            using var reader = XmlReader.Create(new StringReader(xml));
            root = XDocument.Load(reader).Root;
        }
        catch (XmlException)
        {
            return Empty;
        }
        if (root?.Name.LocalName != "toast")
            return Empty;
        var buttons = root.Elements("actions").Elements("action")
            // Yazı bekleyen düğme yazı olmadan, sağ tık menüsündeki de düğme olarak anlamsızdır.
            .Where(a => a.Attribute("hint-inputId") is null && (string?)a.Attribute("placement") != "contextMenu")
            .Select(a => Target((string?)a.Attribute("content"), (string?)a.Attribute("activationType"), (string?)a.Attribute("arguments")))
            .OfType<ToastTarget>()
            .Where(t => t.Label.Length > 0);
        return new ToastXml(
            Target("", (string?)root.Attribute("activationType"), (string?)root.Attribute("launch") ?? ""),
            root.Elements("actions").Elements("input").Any() ? [.. buttons.Where(b => b.Activation == ToastActivation.Uri)] : [.. buttons]);
    }

    private static ToastTarget? Target(string? label, string? type, string? argument) => type switch
    {
        null or "foreground" or "background" => new((label ?? "").Trim(), ToastActivation.App, argument ?? ""),
        "protocol" when IsSafe(argument) => new((label ?? "").Trim(), ToastActivation.Uri, argument!),
        _ => null,
    };

    /// <summary>Bildirimdeki adres yerel dosya veya program çalıştıramasın.</summary>
    private static bool IsSafe(string? argument) =>
        Uri.TryCreate(argument, UriKind.Absolute, out var uri) && !uri.IsFile && !uri.IsUnc && uri.Scheme is not ("shell" or "javascript");
}
