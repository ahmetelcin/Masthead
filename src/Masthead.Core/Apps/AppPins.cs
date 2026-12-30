using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Apps;

/// <param name="Target">Dosyanın tam yolu veya <see cref="StartPrefix"/> ile başlayan Başlat menüsü kaydı.</param>
public sealed record AppPin(string Name, string Target)
{
    public const string StartPrefix = @"shell:AppsFolder\";

    public bool IsStartApp => Target.StartsWith(StartPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Yalnızca bilgisayardaki program, kısayol veya Başlat menüsü kaydı açılır; ağ adresi, komut satırı ve belge açılmaz.</summary>
    public static bool IsValid(string? target)
    {
        if (string.IsNullOrWhiteSpace(target) || target.Length > 1024 || target.Contains('"', StringComparison.Ordinal) || target.Any(char.IsControl))
            return false;
        if (target.StartsWith(StartPrefix, StringComparison.OrdinalIgnoreCase))
            return target.Length > StartPrefix.Length;
        return target.Length > 3 && char.IsAsciiLetter(target[0]) && target[1] == ':' && target[2] == '\\'
            && Path.GetExtension(target).ToLowerInvariant() is ".exe" or ".lnk" or ".url" or ".appref-ms";
    }
}

/// <summary>Kullanıcının seçtiği uygulamaların sayfası.</summary>
public static class AppContent
{
    public const string ModuleId = "pins", ContentId = "list";
    public const int Max = 48;
    private const string OpenPrefix = "open:";

    public static ContentKey Page { get; } = new(ModuleId, ContentId);

    /// <param name="icon">Uygulamanın simgesi; bulunamadıysa <c>null</c>.</param>
    /// <returns>Hiç uygulama yoksa <c>null</c>.</returns>
    public static IslandContent? Build(IReadOnlyList<AppPin> pins, Func<AppPin, byte[]?> icon) => pins.Count == 0 ? null
        : new(ContentId, Texts.Get("page.apps"), Icon: new("\uE71D"), PanelOnly: true, Layout: IslandLayout.Apps,
            Rows: [.. pins.Take(Max).Select((p, i) => new IslandRow($"{i}", p.Name, "", Icon: icon(p) is { } png ? new(Png: png) : new("\uE71D"), Action: $"{OpenPrefix}{i}"))]);

    public static int? Opened(string action) => action.StartsWith(OpenPrefix, StringComparison.Ordinal)
        && int.TryParse(action.AsSpan(OpenPrefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index) ? index : null;
}
