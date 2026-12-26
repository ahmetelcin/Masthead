using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Masthead.Core.Content;
using Masthead.Progress;
using Microsoft.Win32;

namespace Masthead.Steam;

/// <summary>Steam'in kendi dosyalarını okur; Steam'e hiçbir şey göndermez.</summary>
/// <param name="root">Steam klasörü; verilmezse kayıt defterinden bulunur.</param>
internal sealed class SteamReader(string? root = null)
{
    private const int FirstRead = 256 * 1024;

    private readonly Dictionary<int, IslandIcon?> _icons = [];
    private SteamLog _log = new();
    private long _offset = -1;

    /// <summary>Sürmeyen indirme yokken yalnızca günlüğün yeni satırlarına bakar.</summary>
    public IReadOnlyList<ProgressItem> Read()
    {
        string? folder = root ?? Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (string.IsNullOrEmpty(folder))
            return [];
        ReadLog(Path.Combine(folder, "logs", "content_log.txt"));
        // Steam indirme sürerken kapandıysa günlükte bittiği yazmaz.
        if (_log.Active.Count == 0 || root is null && !IsRunning())
            return [];
        string[] libraries = [.. SteamManifest.Libraries(ReadText(Path.Combine(folder, "steamapps", "libraryfolders.vdf")) ?? "").Append(folder)
            .Select(l => Path.Combine(l, "steamapps"))];
        return [.. _log.Active.OrderBy(a => a.Key).Select(a => Item(folder, libraries, a.Key, a.Value)).OfType<ProgressItem>()];
    }

    private ProgressItem? Item(string folder, string[] libraries, int app, SteamStart start)
    {
        string file = string.Create(CultureInfo.InvariantCulture, $"appmanifest_{app}.acf");
        foreach (string library in libraries)
        {
            if (ReadText(Path.Combine(library, file)) is not { } text || SteamManifest.Parse(text) is not { } manifest)
                continue;
            if (!_icons.TryGetValue(app, out var icon))
                _icons[app] = icon = GameIcon.Read(Path.Combine(folder, "appcache", "librarycache", app.ToString(CultureInfo.InvariantCulture)));
            return manifest.ToItem(app, start) with { Icon = icon };
        }
        return null;
    }

    private void ReadLog(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (_offset < 0 || file.Length < _offset) // İlk okuma veya günlük yenilendi.
                (_log, _offset) = (new SteamLog(), Math.Max(0, file.Length - FirstRead));
            if (file.Length == _offset)
                return;
            file.Position = _offset;
            byte[] bytes = new byte[Math.Min(file.Length - _offset, 4 * FirstRead)];
            int read = file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            // Yarım kalan son satır bir sonrakinde okunur.
            int end = Array.LastIndexOf(bytes, (byte)'\n', Math.Max(0, read - 1)) + 1;
            _offset += end;
            foreach (string line in Encoding.UTF8.GetString(bytes, 0, end).Split('\n'))
                _log.Read(line);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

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
