using Masthead.Core.Languages;

namespace Masthead.App.Settings;

/// <summary>Kullanıcının dil seçimi. Metinler açılışta okunduğu için yeniden başlatınca geçerli olur.</summary>
public sealed class LanguageOption(string? selected, Action restart)
{
    /// <summary><c>null</c> ise Windows'un dili.</summary>
    public string? Selected { get; private set; } = selected;

    public static IReadOnlyList<(string Code, string Name)> All => Language.All;

    public bool NeedsRestart => Language.Resolve(Selected) != Language.Code;

    public event Action? Changed;

    public void Set(string? code)
    {
        Selected = code;
        Changed?.Invoke();
    }

    public void Restart() => restart();
}
