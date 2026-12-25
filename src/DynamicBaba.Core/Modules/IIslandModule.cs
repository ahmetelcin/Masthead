using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.Modules;

/// <summary>Adaya içerik veren kaynak. Görünüm üretmez, yalnızca veri yayınlar.</summary>
public interface IIslandModule : IAsyncDisposable
{
    string Id { get; }

    /// <summary>
    /// Modülü çalıştırır. Dönen görev modülün ömrü boyunca sürebilir; arka plan döngüleri
    /// burada beklenmelidir ki hataları ada tarafından yakalanabilsin. Arayüz thread'inde çağrılmaz.
    /// </summary>
    Task StartAsync(IIslandContext context, CancellationToken ct);

    /// <summary>Kullanıcı bu modülün içeriğindeki bir butona bastı.</summary>
    Task OnActionAsync(string contentId, string actionId, CancellationToken ct);
}

/// <summary>Modülün adaya erişebildiği tek yer. Her thread'den çağrılabilir.</summary>
public interface IIslandContext
{
    /// <summary>İçeriği ekler; aynı kimlik varsa günceller. Nerede duracağına ada karar verir.</summary>
    void Publish(IslandContent content);

    void Remove(string contentId);

    void Notify(IslandContent content, TimeSpan? duration = null);

    void Log(string message, Exception? error = null);
}
