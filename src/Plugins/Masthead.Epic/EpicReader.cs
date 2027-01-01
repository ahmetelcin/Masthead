using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Masthead.Core.Content;
using Masthead.Games;
using Masthead.Progress;
using Microsoft.Win32;

namespace Masthead.Epic;

/// <summary>Epic Games Launcher'ın dosyalarını okur; oturum dosyalarına dokunmaz, Launcher'a bir şey göndermez.</summary>
/// <param name="data">Yeni Launcher'ın veri klasörü.</param>
/// <param name="manifests">Eski Launcher'ın kurulum kayıtları.</param>
internal sealed partial class EpicReader(string data, string manifests)
{
    private IconCache<string>? _icons;
    private Dictionary<string, string> _titles = [];
    private DateTime _titlesRead;

    public IReadOnlyList<EpicInstall> Installs { get; private set; } = [];

    public IReadOnlyDictionary<string, string> Titles => _titles;

    public static EpicReader Create()
    {
        string? root = Environment.GetEnvironmentVariable("MASTHEAD_EPIC");
        string old = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher", "AppDataPath", null) as string
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data");
        // Yalnızca denemede: gerçek Launcher yerine sahte bir klasör okunur.
        return root is not null ? new(root, Path.Combine(root, "Manifests"))
            : new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "com.epicgames.eglv2"), Path.Combine(old, "Manifests"));
    }

    public IReadOnlyList<GameInfo> Games()
    {
        ReadTitles();
        var installs = EpicFiles.Installs(ReadText(Path.Combine(data, "installations.jsonl")) ?? "").ToList();
        try
        {
            if (Directory.Exists(manifests))
                installs.AddRange(Directory.EnumerateFiles(manifests, "*.item").Select(f => ReadText(f) is { } text ? EpicFiles.Manifest(text) : null).OfType<EpicInstall>());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Yeni Launcher'ın kaydı yeter.
        }
        // Kaldırılan oyunun kaydı bir süre durabiliyor.
        Installs = [.. installs.GroupBy(i => i.Id, (_, same) => Merge([.. same])).Where(i => File.Exists(Path.Combine(i.Folder, i.Program)))];
        var played = EpicFiles.LastPlayed(ReadText(Path.Combine(data, "last-played.json")) ?? "");
        return [.. Installs.Select(i => EpicFiles.Game(i, _titles, played))];
    }

    /// <summary>Yeni kayıt geçerlidir; ad ve boyut yalnızca eskisinde yazar.</summary>
    private static EpicInstall Merge(EpicInstall[] same) => same[0] with { Name = same.Select(i => i.Name).FirstOrDefault(n => n is not null), Size = same.Max(i => i.Size) };

    public (int Count, IReadOnlySet<string> Words) Queue() => EpicFiles.Queue(ReadText(Path.Combine(data, "download", "queue.json")) ?? "");

    public IReadOnlyList<(string Key, bool Updated, DateTimeOffset At)> Finished() => EpicFiles.Finished(ReadText(Path.Combine(data, "download", "activity.json")) ?? "");

    private void ReadTitles()
    {
        try
        {
            string accounts = Path.Combine(data, "cache", "prod", "account");
            string[] files = Directory.Exists(accounts) ? [.. Directory.EnumerateDirectories(accounts).Select(a => Path.Combine(a, "library-cache.json")).Where(File.Exists)] : [];
            if (files.Length == 0 || files.Max(File.GetLastWriteTimeUtc) is var written && written == _titlesRead)
                return;
            _titlesRead = written;
            _titles = files.OrderBy(File.GetLastWriteTimeUtc).Select(f => EpicFiles.Titles(ReadText(f) ?? "")).SelectMany(t => t).GroupBy(t => t.Key).ToDictionary(g => g.Key, g => g.Last().Value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Adlar bir sonraki turda okunur.
        }
    }

    /// <summary>Kurulu oyunlardan birinin klasöründen çalışan program varsa o oyun.</summary>
    public EpicInstall? Running()
    {
        var folders = Installs.Where(i => !i.IsEngine).Select(i => (Install: i, Folder: Path.GetFullPath(i.Folder).TrimEnd('\\') + '\\')).ToArray();
        if (folders.Length == 0)
            return null;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (PathOf(process.Id) is { } path && folders.FirstOrDefault(f => path.StartsWith(f.Folder, StringComparison.OrdinalIgnoreCase)) is { Install: { } install })
                    return install;
            }
        }
        return null;
    }

    public IslandIcon? Icon(string id) => (_icons ??= new(key =>
        Installs.FirstOrDefault(i => i.Id == key) is { } install ? ProgramIcon.Read(Path.Combine(install.Folder, install.Program)) : null)).Get(id);

    /// <summary>Launcher'ın kendi ikonu; Windows'un bağlantı kaydındaki "dosya,sıra" yazısından bulunur.</summary>
    public static IslandIcon? OwnIcon() => ProgramIcon.Read((Registry.GetValue(@"HKEY_CLASSES_ROOT\com.epicgames.launcher\DefaultIcon", null, null) as string)?.Split(',')[0].Trim('"'));

    private static string? ReadText(string path)
    {
        try
        {
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? PathOf(int id)
    {
        const int QueryLimited = 0x1000;
        nint handle = OpenProcess(QueryLimited, false, id);
        if (handle == 0)
            return null;
        Span<char> path = stackalloc char[1024];
        int length = path.Length;
        bool known = QueryFullProcessImageName(handle, 0, ref MemoryMarshal.GetReference(path), ref length);
        CloseHandle(handle);
        return known ? new string(path[..length]) : null;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(int access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(nint process, int flags, ref char path, ref int size);
}
