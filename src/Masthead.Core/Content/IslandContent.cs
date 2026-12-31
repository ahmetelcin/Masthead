using Masthead.Core.Media;

namespace Masthead.Core.Content;

/// <summary>
/// Adada gösterilen tek içerik modeli. Yerleşik modüller de eklentiler de bunu kullanır;
/// eklentiler ayrı süreçlere taşınabilsin diye yalnızca serileştirilebilir veri taşır.
/// </summary>
/// <param name="PanelOnly">Yalnızca açık panelde sayfa olarak durur, haplarda yer kaplamaz.</param>
/// <param name="Layout">Sayfanın düzeni; verilmezse içerikte ne varsa ona göre seçilir.</param>
/// <param name="Playing">Müzik şu an çalıyor.</param>
/// <param name="JoinTo">O sayfa varsa bu içerik ayrı sayfa olmaz, satırları ona eklenir.</param>
/// <param name="CompanionOf">O sayfa açıkken altındaki ikinci menüde durur, kendi sayfası olmaz.</param>
/// <param name="Replaces">Bu içerik yayındayken o içerik ve aynı kimlikli bildirimi görünmez; kalkınca kendiliğinden geri gelir.
/// İkinci menü başka bir ikinci menünün yerine geçiyorsa yalnızca o açılınca görünür.</param>
/// <param name="Lyrics">Zamanı <paramref name="Timeline"/> ile işleyen sözler.</param>
/// <param name="Sources">Ses çalabilen uygulamalar; birden çoksa ikonlarıyla aralarında geçilir.</param>
/// <param name="Reply">Yalnızca ikinci menüde: kullanıcının yazabileceği kutu.</param>
/// <param name="OfRow">Eşlik ettiği sayfanın hangi satırını anlattığı; o satır işaretli görünür.</param>
/// <param name="Facts">Kapalı adanın bölümlerinde durabilecek kısa bilgiler.</param>
public sealed record IslandContent(
    string Id,
    string Title,
    string? Text = null,
    IslandIcon? Icon = null,
    double? Progress = null,
    IReadOnlyList<IslandAction>? Actions = null,
    IslandTimeline? Timeline = null,
    IReadOnlyList<IslandSlider>? Sliders = null,
    bool PanelOnly = false,
    IReadOnlyList<IslandRow>? Rows = null,
    IslandLayout Layout = IslandLayout.Auto,
    bool Playing = false,
    IReadOnlyList<IslandFact>? Facts = null,
    ContentKey? JoinTo = null,
    ContentKey? CompanionOf = null,
    Lyrics? Lyrics = null,
    IReadOnlyList<IslandSource>? Sources = null,
    IslandReply? Reply = null,
    string? OfRow = null,
    ContentKey? Replaces = null)
{
    // Kurucuya yeni parametre eklenmez: önceden derlenmiş eklentiler açılmaz olur. Yeni alanlar böyle eklenir.

    /// <summary>Şu an kullanılan mikrofon ve kamera; ana hapta nokta olarak görünür.</summary>
    public SensorUse Sensors { get; init; }

    /// <summary><see cref="IslandLayout.Calendar"/> düzeninin içeriği.</summary>
    public IslandCalendar? Calendar { get; init; }

    /// <summary><see cref="IslandLayout.Weather"/> düzeninin içeriği.</summary>
    public IslandWeather? Weather { get; init; }

    /// <summary>İçerik yayındayken kapalı adanın solunda duran simge; üstüne gelinince ada bu içeriğin sayfasıyla açılır.</summary>
    public IslandIcon? Badge { get; init; }

    /// <summary>Balondaki simgenin çevresindeki halka, 0 ile 1 arası; ör. inen oyun.</summary>
    public double? BadgeProgress { get; init; }

    /// <summary>Büyük menüde sayfanın simgesi, ör. programın kendi ikonu; yoksa eklentinin bildirdiği simge kullanılır.</summary>
    public IslandIcon? PageIcon { get; init; }

    /// <summary>Sayfa yalnızca bağlanmayı veya kurulumu anlatıyor: küçük adada yer kaplamaz, büyük menüde durur.</summary>
    public bool Setup { get; init; }

    /// <summary>Bildirimin anlattığı sayfa. Üstüne gelince ada onunla açılır; aynı bilgi iki ayrı sayfa olmaz.</summary>
    public ContentKey? Opens { get; init; }

    /// <summary>Kapalı adayı değiştirmez: simgesi ve ilerlemesi yalnızca soldaki balonda, kendisi açık adada görünür.</summary>
    public IslandContent InBubble() => this with { PanelOnly = true, Badge = Icon, BadgeProgress = Progress };

    /// <summary><see cref="IslandLayout.Detail"/> düzeninde kaydırılarak okunan uzun yazı; satır sonları korunur. <see cref="Text"/> onun üstünde kalır.</summary>
    public string? LongText { get; init; }
}

[Flags]
public enum SensorUse
{
    None = 0,
    Microphone = 1,
    Camera = 2,
    /// <summary>Mikrofon susturulmuş.</summary>
    Muted = 4,
}

public enum IslandLayout
{
    Auto,
    /// <summary>Büyük kapak, süre ve oynatma düğmeleri. Kapalı adada müzik bölümlerini kullanır.</summary>
    Media,
    /// <summary>Büyük başlık ve yanında bütün modüllerin kısa bilgileri.</summary>
    Summary,
    /// <summary>Düğmeler büyük seçenek kutularıdır.</summary>
    Choices,
    /// <summary>Tıklanabilen satırlar; sığmayanlar sırayla gelir.</summary>
    Inbox,
    /// <summary>İkinci menüde uzun metin ve düğmeler.</summary>
    Detail,
    /// <summary>Altında adı yazan simge düğmeleri ve bir kaydırıcı.</summary>
    Controls,
    /// <summary>Günler ve seçili günün etkinlikleri.</summary>
    Calendar,
    /// <summary>Şimdiki hava, sonraki saatler ve günler.</summary>
    Weather,
    /// <summary>Satırlar, altında adı yazan büyük simgelerdir; ne kadar yer varsa o kadarı görünür.</summary>
    Apps,
}

/// <summary>Tıklanınca modüle yalnızca <paramref name="Id"/> gider; delegate taşınmaz.</summary>
/// <param name="Selected">Seçenekler arasında etkin olan; ör. geçerli EQ ayarı.</param>
/// <param name="IconOnly">Adı yazılmaz, yalnızca simgesi görünür.</param>
public sealed record IslandAction(string Id, string Label, IslandIcon? Icon = null, bool Selected = false, bool IconOnly = false);

/// <param name="Id">Tıklanınca eylem olarak gönderilir.</param>
/// <param name="Selected">Adada gösterilen.</param>
public sealed record IslandSource(string Id, string Label, IslandIcon? Icon = null, bool Selected = false, bool Playing = false);

/// <param name="Id">Yazıyla birlikte modüle gönderilir; değişirse kutu yenilenir.</param>
/// <param name="Placeholder">Kutu boşken görünen yazı.</param>
public sealed record IslandReply(string Id, string Placeholder);

/// <param name="Value">0 ile 1 arası.</param>
/// <param name="Action">Kaydırıcının yanındaki küçük düğme; ör. sustur.</param>
public sealed record IslandSlider(string Id, string Label, double Value, IslandAction? Action = null);

/// <param name="Glyph">Segoe Fluent Icons yazı tipindeki simge.</param>
/// <param name="Png">PNG dosyasının baytları.</param>
public sealed record IslandIcon(string? Glyph = null, byte[]? Png = null);

/// <summary>Bir içeriğin ada genelindeki kimliği. İçerik kimlikleri yalnızca kendi modülünde tekildir.</summary>
public readonly record struct ContentKey(string ModuleId, string ContentId);

/// <param name="ReceivedAt">Modülün yayınladığı an (<see cref="TimeProvider.GetTimestamp"/>); süre buradan ilerler.</param>
public sealed record ContentEntry(ContentKey Key, IslandContent Content, long ReceivedAt);

/// <summary>Satır: solda ad, sağda değer.</summary>
/// <param name="Note">Adın yanında soluk açıklama.</param>
/// <param name="Value">0 ile 1 arası; verilirse arada çubuk çizilir.</param>
/// <param name="Action">Tıklanınca gönderilen eylem.</param>
/// <param name="Peek">Fare üstünde durunca gönderilen eylem.</param>
public sealed record IslandRow(string Id, string Label, string Text, double? Value = null, IslandIcon? Icon = null, string? Note = null,
    string? Action = null, string? Peek = null)
{
    /// <summary>Satır başka bir pencereye sürüklenince bırakılacak dosyaların tam yolları.</summary>
    public IReadOnlyList<string>? Files { get; init; }

    /// <summary>Bitmiş madde; adı soluk ve üstü çizili yazılır.</summary>
    public bool Done { get; init; }

    /// <summary>
    /// Oyun üstü tabloda satırın altına çizilen çizgi; eskiden yeniye, 0 (altta) ile 1 (üstte) arası, en çok 240 nokta.
    /// Nokta sayısı sabit kalırsa çizgi akar gibi görünür.
    /// </summary>
    public IReadOnlyList<double>? Graph { get; init; }
}

/// <param name="Month">Ayın adı ve yılı.</param>
/// <param name="Days">Pazartesiden başlayan altı hafta.</param>
/// <param name="DayTitle">Seçili gün.</param>
/// <param name="Events">Seçili günün etkinlikleri; <see cref="IslandRow.Text"/> saatidir.</param>
/// <param name="Empty">Etkinlik yoksa yazan.</param>
public sealed record IslandCalendar(string Month, IReadOnlyList<IslandDay> Days, string DayTitle, IReadOnlyList<IslandRow> Events, string Empty)
{
    /// <summary>Bugün seçili ve bu ay görünüyor; "Bugün" düğmesine gerek yok.</summary>
    public bool IsCurrent { get; init; }
}

/// <param name="Id">Tıklanınca eylem olarak gönderilir.</param>
/// <param name="Name">Ekran okuyucunun okuduğu tam ad.</param>
/// <param name="Outside">Önceki veya sonraki ayın günü.</param>
/// <param name="Marked">O gün etkinlik var.</param>
public sealed record IslandDay(string Id, string Label, string Name, bool Outside, bool Today, bool Selected, bool Marked);

/// <param name="Hours">Sonraki saatler: ad saat, metin sıcaklık.</param>
/// <param name="Days">Bugünden başlayan günler: metin en yüksek ve en düşük, not havanın adı.</param>
public sealed record IslandWeather(string Place, string Feels, IReadOnlyList<IslandRow> Hours, IReadOnlyList<IslandRow> Days);
