using System.Diagnostics;
using System.Globalization;
using System.IO;
using Masthead.Core.Content;
using Masthead.Games;
using Masthead.Progress;
using Microsoft.Win32;

namespace Masthead.Steam;

/// <param name="Running">Açık oyun; yoksa 0.</param>
internal sealed record SteamSnapshot(IReadOnlyList<DownloadView> Downloads, IReadOnlyList<SteamFinish> Finished, int Running, DateTime? RunningSince);

/// <summary>Steam'in kendi dosyalarını okur; Steam'e hiçbir şey göndermez.</summary>
/// <param name="root">Steam klasörü; verilmezse kayıt defterinden bulunur.</param>
internal sealed class SteamReader(string? root = null)
{
    private const string Key = @"HKEY_CURRENT_USER\Software\Valve\Steam";

    private IconCache<int>? _icons;
    private IslandIcon? _own;
    private readonly SteamActivity _activity = new();
    private SteamLogTail? _tail;
    private string _folder = "";
    private (string Path, DateTime Written, Vdf? Apps) _account;

    /// <summary>Steam kurulu mu?</summary>
    public bool IsFound => _folder.Length > 0;

    public SteamSnapshot Read()
    {
        string? folder = root ?? Registry.GetValue(Key, "SteamPath", null) as string;
        if (string.IsNullOrEmpty(folder))
            return new([], [], 0, null);
        if (_tail is null || folder != _folder)
            (_folder, _tail) = (folder, new SteamLogTail(Path.Combine(folder, "logs")));
        var finished = _tail.Read(_activity);
        // Steam indirme veya oyun sürerken kapandıysa günlükte ve kayıt defterinde bittiği yazmaz.
        if (root is null && !IsRunning())
            return new([], finished, 0, null);
        int running = root is null && Registry.GetValue(Key, "RunningAppID", null) is int app and > 0 ? app : 0;
        DownloadView[] downloads = [.. _activity.Active.OrderBy(a => a.Key).Select(a => View(a.Key, a.Value)).OfType<DownloadView>()];
        return new(downloads, finished, running, running > 0 ? _activity.RunningSince(running) : null);
    }

    private DownloadView? View(int app, SteamStart start) =>
        Manifest(app) is { } manifest ? new(app, manifest.Name, manifest, start, _activity.Run(app), Icon(app)) : null;

    /// <returns>Oyun hiçbir kütüphanede yoksa <c>null</c>.</returns>
    public SteamManifest? Manifest(int app)
    {
        var libraries = SteamManifest.Libraries(ReadText(Path.Combine(_folder, "steamapps", "libraryfolders.vdf")) ?? "").Append(_folder);
        string file = string.Create(CultureInfo.InvariantCulture, $"appmanifest_{app}.acf");
        foreach (string library in libraries)
        {
            if (ReadText(Path.Combine(library, "steamapps", file)) is { } text && SteamManifest.Parse(text) is { } manifest)
                return manifest;
        }
        return null;
    }

    /// <summary>Kurulu oyunlar; Steam kapalıyken de okunur.</summary>
    public IReadOnlyList<GameInfo> Games()
    {
        if (_folder.Length == 0)
            return [];
        var account = Account();
        Dictionary<string, GameInfo> games = [];
        foreach (string library in SteamManifest.Libraries(ReadText(Path.Combine(_folder, "steamapps", "libraryfolders.vdf")) ?? "").Append(_folder))
        {
            try
            {
                foreach (string file in Directory.EnumerateFiles(Path.Combine(library, "steamapps"), "appmanifest_*.acf"))
                {
                    if (ReadText(file) is { } text && SteamLibrary.Game(text, account) is { } game)
                        games.TryAdd(game.Id, game);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Sökülmüş diskteki kütüphane.
            }
        }
        return [.. games.Values];
    }

    private Vdf? Account()
    {
        int user = root is null && Registry.GetValue(Key + @"\ActiveProcess", "ActiveUser", null) is int active ? active : 0;
        string users = Path.Combine(_folder, "userdata");
        try
        {
            // Oturum kapalıysa en son kullanılan hesap.
            string? path = user != 0 ? Path.Combine(users, ((uint)user).ToString(CultureInfo.InvariantCulture), "config", "localconfig.vdf")
                : Directory.Exists(users) ? Directory.EnumerateDirectories(users).Select(d => Path.Combine(d, "config", "localconfig.vdf")).Where(File.Exists).MaxBy(File.GetLastWriteTimeUtc) : null;
            if (path is null || !File.Exists(path))
                return null;
            var written = File.GetLastWriteTimeUtc(path);
            if ((_account.Path, _account.Written) != (path, written))
                _account = (path, written, ReadText(path) is { } text ? SteamLibrary.Account(text) : null);
            return _account.Apps;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public IslandIcon? Icon(int app) => (_icons ??= new(id => GameIcon.Read(Path.Combine(_folder, "appcache", "librarycache", id.ToString(CultureInfo.InvariantCulture))))).Get(app);

    /// <summary>Steam'in kendi ikonu.</summary>
    public IslandIcon? OwnIcon => _folder.Length == 0 ? null : _own ??= ProgramIcon.Read(Path.Combine(_folder, "steam.exe"));

    /// <returns>Dosya yoksa veya Steam o an yazıyorsa <c>null</c>.</returns>
    private static string? ReadText(string path)
    {
        try
        {
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return reader.ReadToEnd();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsRunning()
    {
        var found = Process.GetProcessesByName("steam");
        foreach (var process in found)
            process.Dispose();
        return found.Length > 0;
    }
}
