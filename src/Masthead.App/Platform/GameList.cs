using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Masthead.Core.State;
using Microsoft.Win32;

namespace Masthead.App.Platform;

/// <summary>Oyun olduğu bilinen programlar: Windows'un kendi oyun listesi ve mağazaların oyun klasörleri. Yalnızca okunur.</summary>
internal static unsafe partial class GameList
{
    private const string Games = @"System\GameConfigStore\Children", PathValue = "MatchedExeFullPath";
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    /// <summary>Windows oyunu ilk açılışta biraz geç tanıyabilir; liste bundan uzun saklanmaz.</summary>
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(3);

    private static HashSet<string> _listed = [];
    private static long _readAt;

    /// <summary>Kullanıcının seçtikleri; Windows'un listesinden önce gelir.</summary>
    public static GamePrograms Programs { get; private set; } = GamePrograms.None;

    /// <summary>Arayüz thread'inde gelir.</summary>
    public static event Action? Changed;

    public static void Set(GamePrograms programs)
    {
        Programs = programs;
        Changed?.Invoke();
    }

    /// <param name="full">Ekranı kaplıyor.</param>
    /// <param name="scaled">Başka bir program onu ekrana büyütüyor; kullanıcı aksini seçmediyse oyundur.</param>
    public static bool Contains(nint hwnd, bool full, bool scaled = false) =>
        ProgramPath(hwnd) is { } path ? Programs.Choice(path) ?? (scaled || IsKnown(path, full)) : scaled;

    /// <summary>Kullanıcının seçimi olmadan oyun sayılır mıydı?</summary>
    public static bool IsKnown(string path, bool full) =>
        !GameRule.IsTool(path) && (full && GameRule.IsInGameFolder(path) || IsListed(path));

    private static bool IsListed(string path)
    {
        if (_readAt == 0 || Stopwatch.GetElapsedTime(_readAt) > Fresh)
            (_listed, _readAt) = (ReadList(), Stopwatch.GetTimestamp());
        return _listed.Contains(path);
    }

    private static HashSet<string> ReadList()
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var games = Registry.CurrentUser.OpenSubKey(Games);
            foreach (string name in games?.GetSubKeyNames() ?? [])
            {
                using var game = games!.OpenSubKey(name);
                if (game?.GetValue(PathValue) is string path)
                    found.Add(path);
            }
        }
        catch (Exception e) when (e is IOException or SecurityException or UnauthorizedAccessException)
        {
            // Liste okunamıyorsa yalnızca pencerenin biçimine bakılır.
        }
        return found;
    }

    /// <summary>Yönetici olarak çalışan ve hile korumalı oyunlarda da çalışan en dar yetkiyle okunur.</summary>
    internal static string? ProgramPath(nint hwnd)
    {
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        nint process = pid == 0 ? 0 : OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if (process == 0)
            return null;
        const int max = 1024;
        char* buffer = stackalloc char[max];
        uint length = max;
        bool read = QueryFullProcessImageNameW(process, 0, buffer, ref length) != 0;
        CloseHandle(process);
        return read ? new string(buffer, 0, (int)length) : null;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, int inherit, uint pid);

    [LibraryImport("kernel32.dll")]
    private static partial int QueryFullProcessImageNameW(nint process, uint flags, char* path, ref uint length);

    [LibraryImport("kernel32.dll")]
    private static partial int CloseHandle(nint handle);
}
