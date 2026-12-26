namespace DynamicBaba.Core.Notifications;

/// <summary>Windows'un listesine yeni giren bildirim.</summary>
/// <param name="Scenario">Uygulamanın seçtiği tür; normal bildirimde boş.</param>
public sealed record RecentToast(uint Id, DateTimeOffset At, string Scenario);

/// <summary>Windows'un kendi balonu ne zaman görünmeli? Ada onun yerini tutamıyorsa.</summary>
public static class BannerRule
{
    /// <summary>Bundan eski bildirimin balonu ekranda değildir.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);
    /// <summary>Veritabanı, bildirimlerin okunduğu listeden biraz önce değişir.</summary>
    private static readonly TimeSpan Lag = TimeSpan.FromSeconds(1);

    /// <param name="readable">Adanın okuyabildiği bildirimler.</param>
    public static bool Needed(IEnumerable<RecentToast> recent, IReadOnlySet<uint> readable, DateTimeOffset now) =>
        recent.Any(t => now - t.At < Lifetime && (t.Scenario is "incomingCall" or "alarm" || now - t.At > Lag && !readable.Contains(t.Id)));
}
