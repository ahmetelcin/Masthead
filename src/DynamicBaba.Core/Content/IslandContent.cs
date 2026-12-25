namespace DynamicBaba.Core.Content;

/// <summary>
/// Adada gösterilen tek içerik modeli. Yerleşik modüller de ileride pipe'tan bağlanacak
/// eklentiler de bunu kullanır; bu yüzden yalnızca serileştirilebilir veri taşır.
/// </summary>
public sealed record IslandContent(
    string Id,
    string Title,
    string? Text = null,
    IslandIcon? Icon = null,
    double? Progress = null,
    IReadOnlyList<IslandAction>? Actions = null);

/// <summary>Tıklanınca modüle yalnızca <paramref name="Id"/> gider; delegate taşınmaz.</summary>
public sealed record IslandAction(string Id, string Label, IslandIcon? Icon = null);

/// <param name="Glyph">Segoe Fluent Icons yazı tipindeki simge.</param>
/// <param name="Png">PNG dosyasının baytları.</param>
public sealed record IslandIcon(string? Glyph = null, byte[]? Png = null);

/// <summary>Bir içeriğin ada genelindeki kimliği. İçerik kimlikleri yalnızca kendi modülünde tekildir.</summary>
public readonly record struct ContentKey(string ModuleId, string ContentId);

public sealed record ContentEntry(ContentKey Key, IslandContent Content);
