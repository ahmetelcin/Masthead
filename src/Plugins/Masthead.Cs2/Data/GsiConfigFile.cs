using System.Globalization;
using System.Text.RegularExpressions;

namespace Masthead.Cs2;

public enum GsiLink { Missing, Outdated, Current }

/// <summary>
/// CS2'nin <c>cfg</c> klasöründeki tek dosyamız. Başka hiçbir dosyaya yazılmaz; yazma yalnızca kullanıcı isteyince olur.
/// </summary>
public static partial class GsiConfigFile
{
    public const string FileName = "gamestate_integration_masthead.cfg";

    /// <summary>Yalnızca oyuncuya gönderilen bloklar istenir.</summary>
    private static string Render(int port, string token) =>
        $$"""
        // Written by the Masthead Counter-Strike 2 plugin. Remove it from the island.
        "Masthead"
        {
            "uri"       "http://127.0.0.1:{{port.ToString(CultureInfo.InvariantCulture)}}/"
            "timeout"   "5.0"
            "buffer"    "0.1"
            "throttle"  "0.1"
            "heartbeat" "10.0"
            "auth"
            {
                "token" "{{token}}"
            }
            "data"
            {
                "provider"           "1"
                "map"                "1"
                "round"              "1"
                "player_id"          "1"
                "player_state"       "1"
                "player_weapons"     "1"
                "player_match_stats" "1"
            }
        }
        """.ReplaceLineEndings("\n");

    public static GsiLink Check(string cfgFolder, int port, string token)
    {
        string path = Path.Combine(cfgFolder, FileName);
        try
        {
            if (!File.Exists(path))
                return GsiLink.Missing;
            return File.ReadAllText(path) == Render(port, token) ? GsiLink.Current : GsiLink.Outdated;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return GsiLink.Outdated;
        }
    }

    public static void Install(string cfgFolder, int port, string token) => File.WriteAllText(Path.Combine(cfgFolder, FileName), Render(port, token));

    public static void Remove(string cfgFolder) => File.Delete(Path.Combine(cfgFolder, FileName));

    /// <returns>Steam kitaplıklarındaki CS2'nin <c>cfg</c> klasörü; yoksa <c>null</c>.</returns>
    public static string? FindCfgFolder(string? steamRoot)
    {
        if (string.IsNullOrWhiteSpace(steamRoot))
            return null;
        var libraries = new List<string> { steamRoot };
        if (Read(Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf")) is { } list)
            libraries.AddRange(LibraryPath().Matches(list).Select(m => m.Groups[1].Value.Replace("\\\\", "\\", StringComparison.Ordinal)));
        foreach (string library in libraries)
        {
            string apps = Path.Combine(library, "steamapps");
            if (Read(Path.Combine(apps, "appmanifest_730.acf")) is not { } manifest)
                continue;
            string name = InstallFolder().Match(manifest) is { Success: true } m ? m.Groups[1].Value : "Counter-Strike Global Offensive";
            string cfg = Path.Combine(apps, "common", name, "game", "csgo", "cfg");
            if (name is not ("." or "..") && name == Path.GetFileName(name) && Directory.Exists(cfg))
                return cfg;
        }
        return null;
    }

    private static string? Read(string path)
    {
        try
        {
            return File.Exists(path) && new FileInfo(path).Length < 1 << 20 ? File.ReadAllText(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPath();

    [GeneratedRegex("\"installdir\"\\s+\"([^\"]+)\"")]
    private static partial Regex InstallFolder();
}
