using System.Globalization;
using System.Text.RegularExpressions;
using Masthead.Core.Languages;
using Masthead.Progress;

namespace Masthead.Steam;

/// <summary>Steam'in <c>appmanifest_*.acf</c> dosyasından gerekenler.</summary>
public sealed record SteamManifest(string Name, long ToDownload, long Downloaded, long ToStage, long Staged)
{
    public static SteamManifest? Parse(string text)
    {
        string? name = Value(text, "name");
        return name is null ? null
            : new SteamManifest(name, Number("BytesToDownload"), Number("BytesDownloaded"), Number("BytesToStage"), Number("BytesStaged"));

        long Number(string key) => long.TryParse(Value(text, key), NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : 0;
    }

    /// <summary>Kütüphane klasörleri; <c>libraryfolders.vdf</c> içindeki <c>path</c> satırları.</summary>
    public static IReadOnlyList<string> Libraries(string text) =>
        [.. Regex.Matches(text, "\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"").Select(m => Unescape(m.Groups[1].Value))];

    /// <summary>
    /// Steam dosyayı indirme sürerken yenilemeyebilir (atölye içeriklerinde hiç yazmaz). Başlangıçtan
    /// ileri bir değer yoksa yanlış yüzde yerine yalnızca boyut gösterilir.
    /// </summary>
    /// <param name="start">Günlükte görülen başlangıç.</param>
    public ProgressItem ToItem(int app, SteamStart start)
    {
        long total = Math.Max(ToDownload, start.Total);
        string id = string.Create(CultureInfo.InvariantCulture, $"steam-{app}");
        if (total > 0)
        {
            return Downloaded > start.Done
                ? new(id, Name, Math.Clamp((double)Downloaded / total, 0, 1), Size(Downloaded, total))
                : new(id, Name, null, Texts.Format("steam.downloading", ("size", Size(total))));
        }
        // İndirilecek bir şey yoksa yalnızca dosyalar yerleştiriliyordur.
        return new(id, Name, ToStage > 0 && Staged > 0 ? Math.Clamp((double)Staged / ToStage, 0, 1) : null, Texts.Get("steam.preparing"));
    }

    internal static string Size(long total) => Size(total, total).Split(" / ")[1];

    internal static string Size(long done, long total)
    {
        var (unit, name) = total >= 1L << 30 ? (1L << 30, "GB") : (1L << 20, "MB");
        string format = unit == 1L << 30 ? "0.0" : "0";
        string Text(long bytes) => ((double)bytes / unit).ToString(format, Language.Culture);
        return $"{Text(done)} / {Text(total)} {name}";
    }

    private static string? Value(string text, string key)
    {
        var match = Regex.Match(text, $"\"{key}\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"");
        return match.Success ? Unescape(match.Groups[1].Value) : null;
    }

    private static string Unescape(string text) => Regex.Replace(text, "\\\\(.)", "$1");
}

/// <param name="Total">Günlükte yazan indirme boyu; bilinmiyorsa 0.</param>
public readonly record struct SteamStart(long Done, long Total);

/// <summary>
/// Steam'in <c>content_log.txt</c> satırlarından hangi oyunun şu an indiğini çıkarır. Manifest,
/// duraklatılmış indirmeyi sürenden ayırmıyor.
/// </summary>
public sealed partial class SteamLog
{
    private readonly Dictionary<int, SteamStart> _active = [];

    public IReadOnlyDictionary<int, SteamStart> Active => _active;

    public void Read(string line)
    {
        if (StateLine().Match(line) is { Success: true } state && Id(state) is { } changed)
        {
            if (!state.Groups[2].Value.Contains("Update Running", StringComparison.Ordinal))
                _active.Remove(changed);
            else
                _active.TryAdd(changed, default);
        }
        else if (StartLine().Match(line) is { Success: true } start && Id(start) is { } started
            && long.TryParse(start.Groups[2].Value, CultureInfo.InvariantCulture, out long done)
            && long.TryParse(start.Groups[3].Value, CultureInfo.InvariantCulture, out long total))
        {
            _active[started] = new(done, total);
        }
    }

    private static int? Id(Match match) => int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out int id) ? id : null;

    [GeneratedRegex(@"AppID (\d+) state changed : (.*)")]
    private static partial Regex StateLine();

    [GeneratedRegex(@"AppID (\d+) update started : download (\d+)/(\d+)")]
    private static partial Regex StartLine();
}
