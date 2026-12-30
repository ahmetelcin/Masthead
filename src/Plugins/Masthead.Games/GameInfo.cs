namespace Masthead.Games;

/// <summary>Kurulu bir oyun. Mağaza eklentilerinin her birine ayrıca derlenir.</summary>
/// <param name="Id">Mağazanın değişmeyen kimliği; eylem kimliğine de yazılır.</param>
/// <param name="Total">Mağazanın bildirdiği toplam oynama süresi.</param>
/// <param name="Recent">Son iki haftadaki oynama süresi.</param>
public sealed record GameInfo(string Id, string Name, DateTimeOffset? LastPlayed = null, TimeSpan? Total = null, TimeSpan? Recent = null,
    long Size = 0, bool NeedsUpdate = false);
