using System.Globalization;
using System.IO;
using System.Text.Json;
using Masthead.Games;

namespace Masthead.Epic;

/// <param name="Id">Epic'in "artifact" adı; kurulumdan kuruluma değişmez.</param>
/// <param name="Key">Epic'in <c>ad alanı:ürün:artifact</c> anahtarı.</param>
/// <param name="Program">Açılan dosya, <paramref name="Folder"/> içinde.</param>
public sealed record EpicInstall(string Id, string Key, string Folder, string Program, string? Name = null, long Size = 0)
{
    /// <summary>Unreal Engine oyun değildir: listede durur, oynama süresine katılmaz.</summary>
    public bool IsEngine => Key.StartsWith("ue:", StringComparison.Ordinal);
}

/// <summary>Epic Games Launcher'ın kendi dosyaları. Yalnızca okunur; biçimi belgelenmemiştir, bu yüzden eksik ve yabancı alan sorun çıkarmaz.</summary>
public static class EpicFiles
{
    // Eylem kimliği "update:" ile birlikte adanın 64 harflik sınırına sığmalı.
    private const int MaxId = 57;

    /// <summary><c>installations.jsonl</c>: her satır bir kurulumun son hâli, sonraki satır öncekinin yerine geçer.</summary>
    public static IReadOnlyList<EpicInstall> Installs(string lines)
    {
        Dictionary<string, EpicInstall?> found = [];
        foreach (string line in lines.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            using var doc = Parse(line);
            if (doc is null || Text(doc.RootElement, "installationId") is not { } installation)
                continue;
            var item = doc.RootElement;
            // Başka kuruluma bağlı ek içerik (ör. Unreal eklentisi) kendi başına açılmaz.
            bool own = Text(item, "parentInstallationId") is null && !True(item, "isFab");
            // Güncellenirken "complete" kapanır; eski sürüm yazılıysa oyun hâlâ kuruludur.
            bool installed = True(item, "complete") || Text(item, "version") is not null;
            found[installation] = own && installed ? Install(Text(item, "namespace"), Text(item, "itemId"), Text(item, "artifactId"), Text(item, "dir"), Text(item, "launchExecutable")) : null;
        }
        return [.. found.Values.OfType<EpicInstall>()];
    }

    /// <summary>Eski Launcher'ın <c>Manifests\*.item</c> dosyası.</summary>
    public static EpicInstall? Manifest(string text)
    {
        using var doc = Parse(text);
        if (doc is null || True(doc.RootElement, "bIsIncompleteInstall") || True(doc.RootElement, "bIsFab") || !True(doc.RootElement, "bIsApplication"))
            return null;
        var item = doc.RootElement;
        return Install(Text(item, "CatalogNamespace"), Text(item, "CatalogItemId"), Text(item, "AppName"), Text(item, "InstallLocation"), Text(item, "LaunchExecutable")) is { } install
            ? install with { Name = Text(item, "DisplayName"), Size = item.TryGetProperty("InstallSize", out var size) && size.ValueKind == JsonValueKind.Number && size.TryGetInt64(out long bytes) ? bytes : 0 } : null;
    }

    private static EpicInstall? Install(string? space, string? item, string? artifact, string? folder, string? program) =>
        space is null || item is null || artifact is not { Length: <= MaxId } || folder is null || program is null ? null
        // Eksik parçalar açma adresine de yazılır.
        : new[] { space, item, artifact }.All(p => p.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-')) ? new(artifact, $"{space}:{item}:{artifact}", folder, program) : null;

    /// <summary>Kitaplıktaki bütün oyunların adları, artifact kimliğiyle.</summary>
    public static IReadOnlyDictionary<string, string> Titles(string library)
    {
        Dictionary<string, string> titles = [];
        using var doc = Parse(library);
        if (doc is null || !doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return titles;
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object && Text(item, "title") is { } title && item.TryGetProperty("appId", out var app)
                && app.ValueKind == JsonValueKind.Object && Text(app, "appName") is { } name)
                titles[name] = title;
        }
        return titles;
    }

    /// <summary><c>last-played.json</c>: hesap, anahtar, tarih. Aynı oyunun en yenisi alınır.</summary>
    public static IReadOnlyDictionary<string, DateTimeOffset> LastPlayed(string text)
    {
        Dictionary<string, DateTimeOffset> played = [];
        using var doc = Parse(text);
        if (doc is null)
            return played;
        foreach (var account in doc.RootElement.EnumerateObject().Where(a => a.Value.ValueKind == JsonValueKind.Object))
        {
            foreach (var game in account.Value.EnumerateObject())
            {
                if (game.Value.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(game.Value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
                    && (!played.TryGetValue(game.Name, out var known) || time > known))
                    played[game.Name] = time;
            }
        }
        return played;
    }

    /// <summary><c>activity.json</c>: biten kurulum ve güncellemeler, zamanlarıyla.</summary>
    public static IReadOnlyList<(string Key, bool Updated, DateTimeOffset At)> Finished(string text)
    {
        List<(string, bool, DateTimeOffset)> finished = [];
        using var doc = Parse(text);
        if (doc is null)
            return finished;
        foreach (var entry in doc.RootElement.EnumerateObject().Where(a => a.Value.ValueKind == JsonValueKind.Array).SelectMany(a => a.Value.EnumerateArray()))
        {
            if (entry.ValueKind == JsonValueKind.Object && Text(entry, "key") is { } key && Text(entry, "kind") is "installed" or "updated"
                && entry.TryGetProperty("at", out var at) && at.ValueKind == JsonValueKind.Number && at.TryGetDouble(out double time) && time is > 0 and < 253402300800000)
                finished.Add((Text(entry, "key")!, Text(entry, "kind") == "updated", DateTimeOffset.FromUnixTimeMilliseconds((long)time)));
        }
        return finished;
    }

    /// <summary><c>queue.json</c>: süren işlerin sayısı ve içinde geçen bütün yazılar; hangi oyun olduğu bunlardan bulunur.</summary>
    public static (int Count, IReadOnlySet<string> Words) Queue(string text)
    {
        HashSet<string> words = new(StringComparer.Ordinal);
        using var doc = Parse(text);
        if (doc is null || !doc.RootElement.TryGetProperty("operations", out var operations))
            return (0, words);
        JsonElement[] all = operations.ValueKind switch
        {
            JsonValueKind.Array => [.. operations.EnumerateArray()],
            JsonValueKind.Object => [.. operations.EnumerateObject().Select(o => o.Value)],
            _ => [],
        };
        foreach (var operation in all)
            Collect(operation, words, 0);
        return (all.Length, words);
    }

    private static void Collect(JsonElement element, HashSet<string> words, int depth)
    {
        if (depth > 8 || words.Count > 500)
            return;
        if (element.ValueKind == JsonValueKind.String)
            words.Add(element.GetString()!);
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray())
                Collect(item, words, depth + 1);
        else if (element.ValueKind == JsonValueKind.Object)
            foreach (var property in element.EnumerateObject())
                Collect(property.Value, words, depth + 1);
    }

    public static GameInfo Game(EpicInstall install, IReadOnlyDictionary<string, string> titles, IReadOnlyDictionary<string, DateTimeOffset> played) =>
        new(install.Id, Name(install, titles), played.TryGetValue(install.Key, out var last) ? last : null, Size: install.Size);

    public static string Name(EpicInstall install, IReadOnlyDictionary<string, string> titles) => titles.GetValueOrDefault(install.Id) ?? install.Name
        ?? (install.Id.StartsWith("UE_", StringComparison.Ordinal) ? $"Unreal Engine {install.Id[3..]}" : Path.GetFileName(install.Folder.TrimEnd('\\', '/')));

    /// <summary>Launcher'ın masaüstü kısayollarına da yazdığı adres.</summary>
    public static string Link(EpicInstall install) => $"com.epicgames.launcher://apps/{Uri.EscapeDataString(install.Key)}?action=launch&silent=true";

    internal static JsonDocument? Parse(string text)
    {
        try
        {
            var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                return doc;
            doc.Dispose();
        }
        catch (JsonException)
        {
            // Yarım yazılmış dosya; bir sonraki turda yeniden okunur.
        }
        return null;
    }

    internal static string? Text(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text ? text : null;

    private static bool True(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
