namespace DynamicBaba.Core.Content;

/// <summary>
/// Adada gösterilen tek içerik modeli. Yerleşik modüller de ileride pipe'tan bağlanacak
/// eklentiler de bunu kullanır; bu yüzden yalnızca serileştirilebilir veri taşır.
/// </summary>
/// <param name="PanelOnly">Yalnızca açık panelde sayfa olarak durur, haplarda yer kaplamaz.</param>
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
    IReadOnlyList<IslandRow>? Rows = null);

/// <summary>Tıklanınca modüle yalnızca <paramref name="Id"/> gider; delegate taşınmaz.</summary>
/// <param name="Selected">Seçenekler arasında etkin olan; ör. geçerli EQ ayarı.</param>
public sealed record IslandAction(string Id, string Label, IslandIcon? Icon = null, bool Selected = false);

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

/// <summary>Yalnızca gösterilen satır: solda ad, sağda değer.</summary>
/// <param name="Value">0 ile 1 arası; verilirse arada çubuk çizilir.</param>
public sealed record IslandRow(string Id, string Label, string Text, double? Value = null);
