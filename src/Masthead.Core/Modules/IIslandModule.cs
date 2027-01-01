using Masthead.Core.Content;

namespace Masthead.Core.Modules;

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

    /// <summary>Kullanıcı <see cref="IslandReply"/> kutusuna yazıp gönderdi.</summary>
    Task OnReplyAsync(string contentId, string replyId, string text, CancellationToken ct) => Task.CompletedTask;

    /// <summary>
    /// Kullanıcı kaydırıcıyı oynatıyor. Çağrılar sırayla gelir; modül yetişemezse ara değerler
    /// atlanır, son değer her zaman gelir. Modül uyguladığı değeri yeniden yayınlamalıdır.
    /// </summary>
    Task OnSliderAsync(string contentId, string sliderId, double value, CancellationToken ct) => Task.CompletedTask;

    /// <summary>Açık panel göründü veya kapandı. Yoklama gereken modüller yalnızca açıkken okumalı.</summary>
    Task OnPanelAsync(bool open, CancellationToken ct) => Task.CompletedTask;

    /// <summary>
    /// Kullanıcının kapalı adada seçtiği bilgiler. Panel kapalıyken yalnızca burada olan bilgi
    /// için yoklama yapılabilir, o da seyrek.
    /// </summary>
    Task OnSlotsAsync(IReadOnlyCollection<ClosedSlot> slots, CancellationToken ct) => Task.CompletedTask;

    /// <summary>Kullanıcı süre çubuğunu bıraktı. Yalnızca <c>CanSeek</c> verildiyse gelir.</summary>
    Task OnSeekAsync(string contentId, TimeSpan position, CancellationToken ct) => Task.CompletedTask;

    /// <summary>
    /// Kullanıcı bu eklentinin bir ayarını değiştirdi; yeni değer <see cref="IIslandContext.IsOn"/> ile sorulur.
    /// Belirli aralıklarla yenilenen eklenti sırasını beklemeden sayfasını yenilemelidir.
    /// </summary>
    Task OnSettingsAsync(CancellationToken ct) => Task.CompletedTask;

    /// <summary>
    /// Eklenti veya adanın kendisi kaldırılıyor: başka programların ayarına yazılanlar silinir. Yalnızca <c>plugin.json</c>
    /// dosyasında <c>"cleansUp": true</c> varsa çağrılır; modül o sırada hiç başlatılmamış olabilir.
    /// </summary>
    Task CleanUpAsync(CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Modülün adaya erişebildiği tek yer. Her thread'den çağrılabilir.</summary>
public interface IIslandContext
{
    /// <summary>İçeriği ekler; aynı kimlik varsa günceller. Nerede duracağına ada karar verir.</summary>
    void Publish(IslandContent content);

    /// <summary>İçeriği ve aynı kimlikli bildirimi kaldırır.</summary>
    void Remove(string contentId);

    /// <summary>Aynı kimlikli bildirim eskisinin yerine geçer.</summary>
    /// <param name="transient">Ada o an gösteremiyorsa sıraya girmez, atılır.</param>
    /// <param name="dropWhenHidden">Ada tam ekran yüzünden gizliyse sıraya girmez.</param>
    void Notify(IslandContent content, TimeSpan? duration = null, bool transient = false, bool dropWhenHidden = false);

    void Log(string message, Exception? error = null);

    /// <summary>Eklentinin <c>plugin.json</c> dosyasında bildirdiği ayar açık mı? Kullanıcı her an değiştirebilir; gerektiği anda sorulur.</summary>
    bool IsOn(string setting) => true;

    /// <summary><c>"type": "choice"</c> olan ayarda seçili seçeneğin kimliği; öyle bir ayar yoksa <c>null</c>. Kullanıcı her an değiştirebilir.</summary>
    string? Choice(string setting) => null;

    /// <summary>Oynanan oyunun süreci; pencerede oynanan da olabilir. Tanınan bir oyun yoksa 0. Gerektiği anda sorulur.</summary>
    uint GameProcess => 0;

    /// <summary>Oyunu büyüten programın (ör. Lossless Scaling) süreci; yoksa 0. Ürettiği kareleri oyun değil o çizer.</summary>
    uint ScalerProcess => 0;

    /// <summary>Tam ekran bir oyun veya program ya da pencerede bir oyun açık. Oyundan kısa süreliğine çıkılınca hemen değişmez; gerektiği anda sorulur.</summary>
    bool InGame => false;

    /// <summary>Oyunun üstündeki küçük tabloyu gösterir; aynı kimlik varsa günceller. Saniyede bir iki kez yenilemek yeterlidir.</summary>
    void ShowOverlay(IslandOverlay overlay) { }

    void HideOverlay(string id) { }
}
