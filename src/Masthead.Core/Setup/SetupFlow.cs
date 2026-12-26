using Masthead.Core.State;

namespace Masthead.Core.Setup;

public enum SetupPage { Welcome, Look, Programs, Menus, Alerts, Links, Account, Privacy, Done }

/// <summary>
/// İlk açılış ekranının sırası. Seçimler ayarlardaki gibi hemen geçer; burada yalnızca nerede olunduğu ve
/// kurulumun bitip bitmediği tutulur.
/// </summary>
/// <param name="pending">Daha önce bitirilmedi.</param>
public sealed class SetupFlow(bool pending)
{
    public static IReadOnlyList<SetupPage> Pages { get; } = Enum.GetValues<SetupPage>();

    /// <summary>Bitene kadar her açılışta yeniden görünür: ör. dil değişince ada yeniden başlar.</summary>
    public bool Pending { get; private set; } = pending;

    public SetupPage Page { get; private set; }

    /// <summary>Açılış animasyonu gösterildi.</summary>
    public bool Greeted { get; set; }

    public bool IsFirst => Page == Pages[0];

    public bool IsLast => Page == Pages[^1];

    /// <summary>Kaydedilecek hâl değişti.</summary>
    public event Action? Changed;

    /// <summary>
    /// Ayar dosyası hiç yokken geçerli ayarlar. Bildirimler, Windows'un izin sorusu kullanıcı istemeden
    /// çıkmasın diye kapalı başlar.
    /// </summary>
    public static IslandSettings FirstRun(string notices) => new([], null, [notices]) { SetupPending = true };

    public void Next() => Page = Pages[Math.Min((int)Page + 1, Pages.Count - 1)];

    public void Back() => Page = Pages[Math.Max((int)Page - 1, 0)];

    /// <summary>Kalan sayfalarda hazır ayarlar geçerli olur.</summary>
    public void SkipToEnd() => Page = Pages[^1];

    /// <summary>Kullanıcı ayarlardan yeniden açtı; hiçbir seçimi değişmez.</summary>
    public void Restart()
    {
        Page = Pages[0];
        Greeted = false;
        Set(true);
    }

    public void Finish() => Set(false);

    private void Set(bool pending)
    {
        if (pending == Pending)
            return;
        Pending = pending;
        Changed?.Invoke();
    }
}
