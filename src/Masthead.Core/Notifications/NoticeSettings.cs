namespace Masthead.Core.Notifications;

/// <param name="Hidden">Bildirimi adada hiç görünmeyen uygulamalar.</param>
/// <param name="HideText">Gönderen ve metin yerine yalnızca uygulamanın adı.</param>
/// <param name="HideBanners">Windows'un kendi balonu görünmez, bildirimi yalnızca ada gösterir.</param>
/// <param name="Tone">Windows'un standart sesinin yerine çalan <see cref="NoticeTone"/>; <c>null</c> ise Windows'unki çalar.</param>
public sealed record NoticeSettings(IReadOnlyList<NoticeApp> Hidden, bool HideText = false, bool HideBanners = true,
    string? Tone = NoticeSettings.DefaultTone, NoticeVolume Volume = NoticeVolume.Medium)
{
    public const string DefaultTone = "uclu-pes";

    public static NoticeSettings Default { get; } = new([]);

    public bool Shows(string appId) => !Hidden.Any(a => a.Id == appId);

    public NoticeSettings Toggle(NoticeApp app) =>
        this with { Hidden = Shows(app.Id) ? [.. Hidden, app] : [.. Hidden.Where(a => a.Id != app.Id)] };
}

/// <summary>Ayarlar ile bildirim modülünün ortak hâli. Her thread'den kullanılabilir.</summary>
public sealed class NoticeOptions(NoticeSettings settings)
{
    private volatile NoticeSettings _settings = settings;
    private volatile IReadOnlyList<NoticeApp> _seen = [];

    public NoticeSettings Settings => _settings;

    /// <summary>Kullanıcı adayı gizledi; bildirimi Windows'un balonu göstersin.</summary>
    public volatile bool IslandHidden;

    /// <summary>Bildirimler oyun sırasında da görünür.</summary>
    public volatile bool ShowsInGames;

    public event Action? Changed;

    /// <summary>İlk kez bir uygulama bildirim gönderdi. Bildirimleri okuyan thread'de gelir.</summary>
    public event Action? AppFound;

    public void Set(NoticeSettings value)
    {
        _settings = value;
        Changed?.Invoke();
    }

    /// <summary>Menüde seçilebilecekler: bildirim göndermiş olanlar ve kapatılmış olanlar.</summary>
    public IReadOnlyList<NoticeApp> Apps =>
        [.. _seen.Concat(_settings.Hidden).DistinctBy(a => a.Id).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];

    public void Saw(IEnumerable<NoticeApp> apps)
    {
        int before = _seen.Count;
        _seen = [.. _seen.Concat(apps).DistinctBy(a => a.Id)];
        if (_seen.Count != before)
            AppFound?.Invoke();
    }
}
