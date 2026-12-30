using System.Text.Json;
using System.Text.RegularExpressions;
using Masthead.Core.Content;
using Masthead.Core.Languages;
using Masthead.Core.State;

namespace Masthead.Core.Updates;

public enum UpdateMode
{
    /// <summary>Yeni sürümü haber verir, kullanıcı isteyince kurar.</summary>
    Ask,
    /// <summary>Bilgisayar boştayken kendiliğinden kurar.</summary>
    Automatic,
    /// <summary>Hiç bakmaz.</summary>
    Off,
}

/// <param name="Tag">GitHub'daki etiket; indirme adresinde kullanılır.</param>
public sealed record AppRelease(string Tag, Version Version)
{
    /// <summary>Açıklamasındaki yenilikler, <see cref="ReleaseNews.Parse"/> ile okunur.</summary>
    public string? News { get; init; }
}

/// <summary>Güncellemenin ağsız ve dosyasız kuralları.</summary>
public static partial class UpdateRules
{
    /// <summary>Zamanlayıcının aralığı.</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromMinutes(5);

    // Üç adımdan az: bakma anı yanıt gelince yazılır, tam 15 dakika olsaydı üçüncü adım birkaç saniyeyle kaçardı.
    public static readonly TimeSpan CheckEvery = 3 * Tick - TimeSpan.FromMinutes(1), RetryEvery = TimeSpan.FromHours(24), AskEvery = TimeSpan.FromHours(24);

    // Etiket adrese yazılır; sürümden başka bir şey olamaz.
    [GeneratedRegex(@"^v?([0-9]{1,5}(?:\.[0-9]{1,5}){1,2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    /// <returns>Etiket bir sürüm değilse <c>null</c>.</returns>
    public static AppRelease? ParseTag(string? tag) =>
        tag is not null && TagPattern().Match(tag) is { Success: true } match ? new(tag, Three(Version.Parse(match.Groups[1].ValueSpan))) : null;

    /// <summary>GitHub'ın "son sürüm" yanıtı.</summary>
    public static AppRelease? ParseLatest(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("tag_name", out var tag) && tag.ValueKind == JsonValueKind.String
                && ParseTag(tag.GetString()) is { } release
                ? release with { News = doc.RootElement.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String ? ReleaseNews.Find(body.GetString()) : null } : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Derlemenin sürümü: <c>1.2.0+9cb9ec1</c>. Kurulum dosyasında sonu boşlukla doldurulur.</summary>
    public static Version ParseProduct(string? text) => ParseTag(text?.Split('+')[0].TrimEnd())?.Version ?? new Version(0, 0, 0);

    /// <summary>Exe'nin içindeki sürüm imzanın kapsamındadır: imzalı eski bir exe yeni etiketle sunulsa da kurulmaz.</summary>
    public static bool Fits(Version inside, Version offered, Version current) => inside == offered && inside > current;

    /// <summary>Saat geri alınmışsa süre sonsuza uzamasın.</summary>
    public static bool IsDue(DateTimeOffset last, TimeSpan every, DateTimeOffset now) => now < last || now - last >= every;

    private static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}

/// <summary>Son bakılan zaman ve kullanıcının ertelediği sürüm.</summary>
/// <param name="Tag">Bulunan yeni sürüm; ada yeniden açılınca da bilinsin.</param>
public sealed record UpdateState(DateTimeOffset Checked = default, string? Tag = null, string? AskedTag = null, DateTimeOffset Asked = default)
{
    /// <summary>Kullanıcının "Sonra" dediği an; o günden sonra yeniden gösterilir.</summary>
    public DateTimeOffset Postponed { get; init; }

    /// <summary>Kendiliğinden kurulması denenen sürüm: kurulum yarıda kalırsa aynı gün yeniden denenmez.</summary>
    public string? TriedTag { get; init; }

    public DateTimeOffset Tried { get; init; }

    /// <summary><see cref="Tag"/> sürümünün yenilikleri.</summary>
    public string? News { get; init; }

    /// <summary>Kurulduğu haber verilen son sürüm.</summary>
    public string? ToldTag { get; init; }

    /// <summary>Bu sürümü güncelleme kurdu ve henüz söylenmedi.</summary>
    public bool ShouldTell(Version current) => TriedTag != ToldTag && UpdateRules.ParseTag(TriedTag)?.Version == current;

    public bool IsPostponed(DateTimeOffset now) => !UpdateRules.IsDue(Postponed, UpdateRules.AskEvery, now);

    public bool MayInstall(DateTimeOffset now) => Tag is not null && (Tag != TriedTag || UpdateRules.IsDue(Tried, UpdateRules.RetryEvery, now));

    public string Serialize() => JsonSerializer.Serialize(this, JsonSerializerOptions.Web);

    public static UpdateState Parse(string? json)
    {
        try
        {
            return json is null ? new() : JsonSerializer.Deserialize<UpdateState>(json, JsonSerializerOptions.Web) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public bool ShouldAsk(DateTimeOffset now) => Tag is not null && !IsPostponed(now) && (Tag != AskedTag || UpdateRules.IsDue(Asked, UpdateRules.AskEvery, now));
}

/// <summary>Büyük menünün altındaki "yeni sürüm var" satırı.</summary>
/// <param name="Text">Açıklama, indirmenin durumu veya neden kurulamadığı.</param>
/// <param name="Busy">İniyor; düğmeler görünmez.</param>
public sealed record UpdateOffer(Version Version, string Text, bool Busy);

/// <summary>"Yeni sürüm var" hapı.</summary>
public static class UpdateNotice
{
    public const string ModuleId = "updates", MenuId = "menu", InstallAction = "install", LaterAction = "later", NewsAction = "news", OwnNewsAction = "own";

    /// <param name="headline">Sürümün başlığı; bilinmiyorsa <c>null</c>.</param>
    public static NotificationEntry Build(Version version, string? headline) => new(new(ModuleId, "new"),
        new IslandContent("new", Texts.Format("update.title", ("version", version)), headline ?? Texts.Get("update.text"), new("\uE896"),
            Actions: [new(InstallAction, Texts.Get("update.now")), new(NewsAction, Texts.Get("update.notes")), new(LaterAction, Texts.Get("update.later"))]), TimeSpan.FromSeconds(15));

    /// <summary>Güncelleme kuruldu ve uygulama yeniden açıldı.</summary>
    public static NotificationEntry Installed(Version version, string headline) => new(new(ModuleId, "installed"),
        new IslandContent("installed", Texts.Format("update.installed", ("version", version)), headline, new("\uE896"),
            Actions: [new(OwnNewsAction, Texts.Get("update.notes"))]), TimeSpan.FromSeconds(12));
}
