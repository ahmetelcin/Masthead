using System.Globalization;
using System.Text.Json;
using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Epic;

/// <param name="Page">Mağaza sayfasının adı; yoksa ücretsiz oyunlar sayfası açılır.</param>
public sealed record FreeGame(string Id, string Title, DateTimeOffset From, DateTimeOffset Until, string? Page);

/// <summary>Epic'in herkese açık ücretsiz oyun listesi. Hesap bilgisi gönderilmez.</summary>
public static class FreeGames
{
    public const string PageId = "free", OpenPrefix = "free:", AllAction = "free-all";
    private static readonly IslandIcon Glyph = new("\uF133");

    public static Uri Source(string language, string country) => new("https://store-site-backend-static.ak.epicgames.com/freeGamesPromotions"
        + $"?locale={Uri.EscapeDataString(language)}&country={Uri.EscapeDataString(country)}&allowCountries={Uri.EscapeDataString(country)}");

    /// <returns>Tamamı ücretsiz olan şimdiki ve sıradaki oyunlar; liste okunamadıysa <c>null</c>.</returns>
    public static IReadOnlyList<FreeGame>? Parse(string text)
    {
        using var doc = EpicFiles.Parse(text);
        if (doc is null || !Under(doc.RootElement, "data", "Catalog", "searchStore", "elements", out var elements) || elements.ValueKind != JsonValueKind.Array)
            return null;
        List<FreeGame> games = [];
        foreach (var item in elements.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || EpicFiles.Text(item, "id") is not { Length: <= 50 } id || EpicFiles.Text(item, "title") is not { } title
                || !item.TryGetProperty("promotions", out var promotions) || promotions.ValueKind != JsonValueKind.Object)
                continue;
            foreach (var offer in Offers(promotions, "promotionalOffers").Concat(Offers(promotions, "upcomingPromotionalOffers")))
            {
                // Listede yalnızca indirimli oyunlar da olur.
                if (offer.TryGetProperty("discountSetting", out var discount) && discount.ValueKind == JsonValueKind.Object
                    && discount.TryGetProperty("discountPercentage", out var left) && left.ValueKind == JsonValueKind.Number && left.TryGetInt32(out int percent) && percent == 0
                    && Time(offer, "startDate") is { } from && Time(offer, "endDate") is { } until)
                {
                    games.Add(new(id, title, from, until, Page(item)));
                    break;
                }
            }
        }
        return [.. games.OrderBy(g => g.From).ThenBy(g => g.Title, StringComparer.Ordinal)];
    }

    /// <param name="owned">Kitaplıkta zaten bulunan oyunların adları.</param>
    public static IslandContent? Content(IReadOnlyList<FreeGame> games, IReadOnlySet<string> owned, DateTimeOffset now)
    {
        var rows = games.Where(g => g.Until > now).Take(ContentRules.MaxInboxRows).Select(g => new IslandRow(g.Id, g.Title,
            g.From <= now ? Texts.Format("free.until", ("date", Day(g.Until, now))) : Texts.Format("free.from", ("date", Day(g.From, now))),
            Icon: Glyph, Note: owned.Contains(g.Title) ? Texts.Get("free.owned") : null, Action: OpenPrefix + g.Id)).ToArray();
        return rows.Length == 0 ? null : new IslandContent(PageId, Texts.Get("free.title"), Icon: Glyph, Actions: [new(AllAction, Texts.Get("free.store"))],
            PanelOnly: true, Rows: rows, Layout: IslandLayout.Inbox);
    }

    /// <summary>Daha önce bildirilmemiş, kitaplıkta olmayan ve şu an ücretsiz oyunlar.</summary>
    public static (IslandContent? Notice, IReadOnlyList<string> Ids) News(IReadOnlyList<FreeGame> games, IReadOnlySet<string> owned, IReadOnlySet<string> announced, DateTimeOffset now)
    {
        FreeGame[] fresh = [.. games.Where(g => g.From <= now && g.Until > now && !announced.Contains(g.Id) && !owned.Contains(g.Title))];
        if (fresh.Length == 0)
            return (null, []);
        string names = string.Join(", ", fresh.Select(g => g.Title));
        return (new IslandContent("free-news", Texts.Get("free.news"), Texts.Format("free.newsText", ("games", names), ("date", Day(fresh.Min(g => g.Until), now))), Glyph,
            Actions: fresh is [var only] ? [new(OpenPrefix + only.Id, Texts.Get("free.open"))] : [new(AllAction, Texts.Get("free.open"))]) { Opens = new("epic", PageId) }, [.. fresh.Select(g => g.Id)]);
    }

    public static string Link(FreeGame? game) => game?.Page is { } page ? $"https://store.epicgames.com/p/{page}" : "https://store.epicgames.com/free-games";

    private static string Day(DateTimeOffset time, DateTimeOffset now)
    {
        // Süresiz olan 9999'un sonuyla yazılır; saat dilimine çevrilince takvimden taşar.
        var (local, today) = (time.Year is > 1 and < 9999 ? time.ToOffset(now.Offset) : time, now.Date);
        string clock = local.ToString("t", Language.Culture);
        return local.Date == today ? clock : $"{local.ToString("d MMM", Language.Culture)} {clock}";
    }

    private static string? Page(JsonElement item)
    {
        string? page = Mapped(item, "offerMappings") ?? (item.TryGetProperty("catalogNs", out var space) && space.ValueKind == JsonValueKind.Object ? Mapped(space, "mappings") : null)
            ?? EpicFiles.Text(item, "productSlug")?.Replace("/home", "", StringComparison.Ordinal);
        // Adres dışarıdan gelir; mağaza sayfası dışına çıkamasın.
        return page is { Length: > 0 and < 200 } && page.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? page : null;
    }

    private static string? Mapped(JsonElement element, string name) => element.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
        ? list.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.Object).Select(m => EpicFiles.Text(m, "pageSlug")).FirstOrDefault(p => p is not null) : null;

    private static IEnumerable<JsonElement> Offers(JsonElement promotions, string name) => promotions.TryGetProperty(name, out var groups) && groups.ValueKind == JsonValueKind.Array
        ? groups.EnumerateArray().Where(g => g.ValueKind == JsonValueKind.Object && g.TryGetProperty("promotionalOffers", out var offers) && offers.ValueKind == JsonValueKind.Array)
            .SelectMany(g => g.GetProperty("promotionalOffers").EnumerateArray()).Where(o => o.ValueKind == JsonValueKind.Object) : [];

    private static DateTimeOffset? Time(JsonElement offer, string name) => EpicFiles.Text(offer, name) is { } text
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null;

    private static bool Under(JsonElement element, string a, string b, string c, string d, out JsonElement found)
    {
        found = element;
        foreach (string name in new[] { a, b, c, d })
        {
            if (found.ValueKind != JsonValueKind.Object || !found.TryGetProperty(name, out found))
                return false;
        }
        return true;
    }
}
