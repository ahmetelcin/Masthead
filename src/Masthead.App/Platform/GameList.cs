using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace Masthead.App.Platform;

/// <summary>Oyun olduğu bilinen programlar: Windows'un kendi oyun listesi ve Steam'in oyun klasörleri. Yalnızca okunur.</summary>
internal static unsafe partial class GameList
{
    private const string Games = @"System\GameConfigStore\Children", PathValue = "MatchedExeFullPath";
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    /// <summary>Son bakılan program; Windows oyunu ilk açılışta biraz geç tanıyabildiği için "oyun değil" yanıtı saklanmaz.</summary>
    private static string? _known;

    public static bool Contains(nint hwnd)
    {
        if (ProgramPath(hwnd) is not { } path)
            return false;
        if (path.Equals(_known, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!path.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) && !IsListed(path))
            return false;
        _known = path;
        return true;
    }

    private static bool IsListed(string path)
    {
        try
        {
            using var games = Registry.CurrentUser.OpenSubKey(Games);
            foreach (string name in games?.GetSubKeyNames() ?? [])
            {
                using var game = games!.OpenSubKey(name);
                if (path.Equals(game?.GetValue(PathValue) as string, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch (Exception e) when (e is IOException or SecurityException or UnauthorizedAccessException)
        {
            // Liste okunamıyorsa yalnızca pencerenin biçimine bakılır.
        }
        return false;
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
