using System.Xml;
using System.Xml.Linq;

namespace Masthead.Core.Notifications;

public enum ToastActivation
{
    /// <summary>Uygulamanın kendisine iletilir.</summary>
    App,
    /// <summary>Bir adres açılır.</summary>
    Uri,
}

/// <param name="Label">Düğmenin adı; bildirimin kendisine tıklamada boştur.</param>
public sealed record ToastTarget(string Label, ToastActivation Activation, string Argument);

/// <param name="InputId">Uygulamanın yazıyı aradığı ad.</param>
/// <param name="Argument">Gönder düğmesinin iletisi.</param>
public sealed record ToastReply(string InputId, string Placeholder, string Argument);

/// <summary>Bildirimin kendi tanımındaki tıklama hedefi ve düğmeler.</summary>
/// <param name="PlaysStandardSound">Windows'un standart bildirim sesiyle gelir; sessiz, kendi sesi olan veya sürekli çalan değil.</param>
/// <param name="Scenario">Uygulamanın seçtiği tür (ör. <c>reminder</c>); normal bildirimde boş.</param>
public sealed record ToastXml(ToastTarget? Launch, IReadOnlyList<ToastTarget> Buttons, ToastReply? Reply = null, string Scenario = "", bool PlaysStandardSound = true)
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
        var inputs = root.Elements("actions").Elements("input").ToArray();
        string[] boxes = [.. inputs.Where(i => (string?)i.Attribute("type") == "text").Select(i => (string?)i.Attribute("id")).OfType<string>()];
        // Sağ tık menüsündekiler düğme değildir.
        var actions = root.Elements("actions").Elements("action").Where(a => (string?)a.Attribute("placement") != "contextMenu")
            .Select(a => (Input: (string?)a.Attribute("hint-inputId"),
                Target: Target((string?)a.Attribute("content"), (string?)a.Attribute("activationType"), (string?)a.Attribute("arguments"))))
            .Where(a => a.Target is not null).ToArray();
        // Hangi düğmenin yazıyı gönderdiği yazılmamışsa ancak tek düğme varken bellidir.
        var plain = actions.Where(a => a.Target!.Activation == ToastActivation.App).ToArray();
        var send = inputs.Length != 1 || boxes.Length != 1 ? default
            : plain.FirstOrDefault(a => a.Input == boxes[0]) is { Target: not null } linked ? linked
            : plain is [{ Input: null } only] ? only : default;
        var reply = send.Target is null ? null
            : new ToastReply(boxes[0], ((string?)inputs[0].Attribute("placeHolderContent") ?? "").Trim(), send.Target.Argument);
        // Kutu varken öteki düğmelerin yazı bekleyip beklemediği ancak gönderen düğme bağlıysa bilinir.
        bool clear = inputs.Length == 0 || send.Input is not null;
        return new ToastXml(
            Target("", (string?)root.Attribute("activationType"), (string?)root.Attribute("launch") ?? ""),
            [.. actions.Where(a => a.Input is null && a.Target!.Label.Length > 0 && (clear || a.Target.Activation == ToastActivation.Uri)).Select(a => a.Target!)],
            reply, (string?)root.Attribute("scenario") ?? "", IsStandard(root));
    }

    private static bool IsStandard(XElement root)
    {
        const string windows = "ms-winsoundevent:Notification.";
        // Aramanın ve alarmın sesi yazılmasa da süreklidir.
        if ((string?)root.Attribute("scenario") is "incomingCall" or "alarm")
            return false;
        var audio = root.Element("audio");
        return !string.Equals((string?)audio?.Attribute("silent"), "true", StringComparison.OrdinalIgnoreCase)
            && (audio?.Attribute("src") is not { Value: { Length: > 0 } src }
                || src.StartsWith(windows, StringComparison.OrdinalIgnoreCase) && !src.StartsWith(windows + "Looping", StringComparison.OrdinalIgnoreCase));
    }

    private static ToastTarget? Target(string? label, string? type, string? argument) => type switch
    {
        null or "foreground" or "background" => new((label ?? "").Trim(), ToastActivation.App, argument ?? ""),
        "protocol" when IsSafe(argument) => new((label ?? "").Trim(), ToastActivation.Uri, argument!),
        _ => null,
    };

    /// <summary>Bildirimdeki adres yerel dosya veya program çalıştıramasın.</summary>
    private static bool IsSafe(string? argument) =>
        Uri.TryCreate(argument, UriKind.Absolute, out var uri) && !uri.IsFile && !uri.IsUnc && !Unsafe.Contains(uri.Scheme);

    /// <summary>
    /// Windows'un kendi açtığı, geçmişte dosya veya komut çalıştırmak için kullanılmış adresler. Uygulamaların kendi adresleri
    /// (Discord, Steam…) çok çeşitli olduğu için izinlilerin listesi tutulamaz.
    /// </summary>
    private static readonly HashSet<string> Unsafe = new(StringComparer.OrdinalIgnoreCase)
    {
        "shell", "javascript", "vbscript", "data", "res", "mk", "its", "ms-its", "mhtml", "hcp", "ldap", "telnet",
        "search", "search-ms", "ms-msdt", "ms-officecmd", "ms-appinstaller", "ms-cxh", "ms-cxh-full", "ms-quick-assist",
    };
}
