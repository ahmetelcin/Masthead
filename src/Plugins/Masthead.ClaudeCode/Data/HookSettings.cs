using System.Globalization;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Masthead.ClaudeCode;

public enum SetupResult { Done, Unchanged, Invalid, Failed }

/// <summary>
/// Claude Code'un <c>settings.json</c> dosyasına hook kaydı ekler ve siler. Başka hiçbir şeye dokunmaz, önce yedek alır,
/// dosyayı tek hamlede değiştirir; anlayamadığı dosyayı olduğu gibi bırakır.
/// Hook, Windows'un kendi <c>curl.exe</c>'sini çalıştırır: HTTP hook ada kapalıyken terminalde her adımda hata yazar ve
/// bitmiş bir oturumu uyandıramaz. Adres ve anahtar eklentinin veri klasöründeki dosyadadır, ayara yazılmaz.
/// </summary>
public static class HookSettings
{
    public const string CallFile = "masthead-claude-code.curl";

    /// <summary>Claude Code'un hook'u bekleyeceği saniye. Adadaki beklemeler bunlardan kısadır.</summary>
    public const int RequestTimeout = 600, ReplyTimeout = 3600;

    private enum Run
    {
        /// <summary>Claude yanıtı bekler.</summary>
        Wait,
        /// <summary>Claude beklemez.</summary>
        Background,
        /// <summary>Claude beklemez; ada yazı dönerse bitmiş oturum onunla uyanır (çıkış kodu 2).</summary>
        Wake,
    }

    private static readonly (string Event, Run Run, int Timeout)[] Events =
    [
        ("Stop", Run.Wake, ReplyTimeout),
        // Claude Code kendi penceresini de aynı anda gösterir; hangisi önce cevaplanırsa o geçerlidir. Sorular da buradan gelir.
        ("PermissionRequest", Run.Wait, RequestTimeout),
        ("Notification", Run.Background, 5),
        ("UserPromptSubmit", Run.Background, 5),
        ("PostToolUse", Run.Background, 5),
        ("PostToolUseFailure", Run.Background, 5),
        ("PermissionDenied", Run.Background, 5),
        ("SessionEnd", Run.Wait, 2),
    ];

    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <param name="data">Eklentinin veri klasörü. Komut satırını bozacak karakter taşıyorsa bağlanılmaz.</param>
    public static SetupResult Install(string path, string data, string url, string token)
    {
        if (data.AsSpan().IndexOfAny("&|<>^%!\"\r\n") >= 0)
            return SetupResult.Failed;
        try
        {
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, CallFile), Call(url, token));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SetupResult.Failed;
        }
        return Change(path, root =>
        {
            Strip(root);
            if (root["hooks"] is not JsonObject hooks)
                root["hooks"] = hooks = [];
            foreach (var entry in Events)
            {
                if (hooks[entry.Event] is not JsonArray groups)
                    hooks[entry.Event] = groups = [];
                groups.Add((JsonNode)new JsonObject { ["hooks"] = new JsonArray(Handler(entry.Run, entry.Timeout, data)) });
            }
        });
    }

    public static SetupResult Remove(string path, string data)
    {
        var result = File.Exists(path) ? Change(path, Strip) : SetupResult.Unchanged;
        if (result is SetupResult.Done or SetupResult.Unchanged)
        {
            try
            {
                File.Delete(Path.Combine(data, CallFile));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Ayarda kaydı kalmadı; dosyayı artık kimse kullanmaz.
            }
        }
        return result;
    }

    private static string Call(string url, string token) => $"""
        url = "{url}"
        header = "{HookServer.TokenHeader}: {token}"
        header = "Content-Type: application/json"
        header = "Expect:"
        data-binary = "@-"
        silent
        fail
        noproxy = "*"
        connect-timeout = 1
        max-time = {(ReplyTimeout - 5).ToString(CultureInfo.InvariantCulture)}

        """.ReplaceLineEndings("\n");

    private static JsonObject Handler(Run run, int timeout, string data)
    {
        string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        // Klasör "cd" ile verilir: komutun içindeki tırnaklar cmd'ye bozuk ulaşır.
        string call = $"cd /d {data} && {system}\\curl.exe -K {CallFile} -H {HookServer.EntryHeader}:%CLAUDE_CODE_ENTRYPOINT% -H {HookServer.ProcessHeader}:%CLAUDE_PID%";
        var handler = new JsonObject
        {
            ["type"] = "command",
            ["command"] = $"{system}\\cmd.exe",
            ["args"] = new JsonArray("/d", "/s", "/c", run == Run.Wake ? $"{call} && exit 2 || exit 0" : $"{call} & exit 0"),
            ["timeout"] = timeout,
        };
        if (run != Run.Wait)
            handler[run == Run.Wake ? "asyncRewake" : "async"] = true;
        return handler;
    }

    /// <summary>Bütün olaylarda bu sürümün kaydı ve veri klasöründe bu adres ile anahtar var mı? Yalnızca okur.</summary>
    public static bool IsInstalled(string path, string data, string url, string token)
    {
        try
        {
            string call = Path.Combine(data, CallFile);
            if (!File.Exists(path) || !File.Exists(call) || File.ReadAllText(call) != Call(url, token) || Parse(File.ReadAllText(path))?["hooks"] is not JsonObject hooks)
                return false;
            return Events.All(e => hooks[e.Event] is JsonArray groups && groups.Any(g => (g as JsonObject)?["hooks"] is JsonArray handlers
                && handlers.Any(h => JsonNode.DeepEquals(h, Handler(e.Run, e.Timeout, data)))));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    /// <summary>Kullanıcının ayarı bütün hook'ları kapatıyor mu?</summary>
    public static bool Blocked(string path)
    {
        try
        {
            return File.Exists(path) && Parse(File.ReadAllText(path))?["disableAllHooks"] is JsonValue off && off.TryGetValue(out bool value) && value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    private static bool IsOurs(JsonNode? handler) => (handler as JsonObject)?["args"] is JsonArray args
        && args.Any(a => a is JsonValue value && value.TryGetValue(out string? text) && text.Contains($"curl.exe -K {CallFile} ", StringComparison.Ordinal));

    /// <summary>Yalnızca bu eklentinin kayıtlarını siler; onlarla boşalan grup, olay ve <c>hooks</c> da silinir.</summary>
    private static void Strip(JsonObject root)
    {
        if (root["hooks"] is not JsonObject hooks)
            return;
        bool removed = false;
        foreach (var (name, node) in hooks.ToArray())
        {
            if (node is not JsonArray groups)
                continue;
            bool any = false;
            foreach (var group in groups.ToArray())
            {
                if ((group as JsonObject)?["hooks"] is not JsonArray handlers)
                    continue;
                var ours = handlers.Where(IsOurs).ToArray();
                foreach (var handler in ours)
                    handlers.Remove(handler);
                any |= ours.Length > 0;
                if (ours.Length > 0 && handlers.Count == 0)
                    groups.Remove(group);
            }
            if (any && groups.Count == 0)
                hooks.Remove(name);
            removed |= any;
        }
        if (removed && hooks.Count == 0)
            root.Remove("hooks");
    }

    /// <returns>Dosya nesne değilse, aynı ad iki kez geçiyorsa veya hook'lar beklenen biçimde değilse <c>null</c>.</returns>
    private static JsonObject? Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];
        using (var document = JsonDocument.Parse(text))
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object || Repeated(document.RootElement))
                return null;
            if (document.RootElement.TryGetProperty("hooks", out var hooks)
                && (hooks.ValueKind != JsonValueKind.Object || hooks.EnumerateObject().Any(e => e.Value.ValueKind != JsonValueKind.Array)))
                return null;
        }
        return JsonNode.Parse(text) as JsonObject;
    }

    private static bool Repeated(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().GroupBy(p => p.Name, StringComparer.Ordinal).Any(g => g.Count() > 1)
            || element.EnumerateObject().Any(p => Repeated(p.Value)),
        JsonValueKind.Array => element.EnumerateArray().Any(Repeated),
        _ => false,
    };

    private static SetupResult Change(string path, Action<JsonObject> change)
    {
        string? temporary = null;
        try
        {
            bool exists = File.Exists(path);
            string text = exists ? File.ReadAllText(path) : "";
            if (Parse(text) is not { } root)
                return SetupResult.Invalid;
            var before = root.DeepClone();
            change(root);
            if (JsonNode.DeepEquals(before, root))
                return SetupResult.Unchanged;

            // Bağlantı ise hedefi değiştirilir, bağlantının kendisi kalır.
            string target = exists ? File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path : path;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
            temporary = $"{target}.{RandomNumberGenerator.GetHexString(8)}.tmp";
            File.WriteAllText(temporary, root.ToJsonString(Written));
            if (exists)
            {
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                File.Copy(target, $"{path}.masthead-{stamp}-{RandomNumberGenerator.GetHexString(4)}.bak");
                File.Replace(temporary, target, null);
            }
            else
            {
                File.Move(temporary, target);
            }
            return SetupResult.Done;
        }
        catch (JsonException)
        {
            return SetupResult.Invalid;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SetupResult.Failed;
        }
        finally
        {
            if (temporary is not null && File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
