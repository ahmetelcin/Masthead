namespace Masthead.Core.Content;

/// <summary>
/// Oyunun üstünde duran küçük tablo. Fareyi ve klavyeyi hiç almaz, oyuna dokunmaz. Ekranını ve yerini eklentinin
/// ayar sayfasından kullanıcı seçer. Aynı kimlikle yeniden verilince yalnızca değişen yazılar yenilenir.
/// </summary>
/// <param name="Id"><c>plugin.json</c> dosyasındaki <c>overlays</c> kaydının kimliği.</param>
/// <param name="Rows">Solda ad, sağda değer; çubuk, simge ve not da gösterilir. Tıklanmaz.</param>
public sealed record IslandOverlay(string Id, IReadOnlyList<IslandRow> Rows)
{
    public string? Title { get; init; }

    /// <summary>Yalnızca bir ekranda tam ekran program varken görünür.</summary>
    public bool OnlyInGame { get; init; }
}
