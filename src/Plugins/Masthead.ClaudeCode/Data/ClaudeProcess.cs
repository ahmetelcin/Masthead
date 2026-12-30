using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Masthead.ClaudeCode;

/// <summary>
/// Hook'u çağıran Claude Code süreci. Başka bir programın veya başka bir oturumun açtığı oturumlar (<c>claude -p</c>, SDK)
/// kullanıcının sohbeti değildir: adada görünmez ve cevap beklenerek tutulmaz, yoksa kapanamazlar.
/// </summary>
public static partial class ClaudeProcess
{
    private const int MaxParents = 16;

    /// <param name="others">Bilinen öteki oturumların süreçleri; bunlardan birinin altında açılan oturum arka plandadır.</param>
    public static bool IsBackground(HookCall call, IReadOnlySet<int> others) => call.Entry?.StartsWith("sdk", StringComparison.OrdinalIgnoreCase) == true
        || call.Process != 0 && (IsOneShot(CommandLine(call.Process)) || Parents(call.Process).Any(others.Contains));

    /// <summary>Komut satırında tek başına duran <c>-p</c> veya <c>--print</c>.</summary>
    public static bool IsOneShot(string? commandLine)
    {
        if (commandLine is null)
            return false;
        // Tırnak içindeki yazı istemdir; "-p" orada geçebilir.
        string bare = string.Concat(commandLine.Split('"').Where((_, i) => i % 2 == 0));
        return bare.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(a => a is "-p" or "--print");
    }

    public static bool IsRunning(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // Var ama açılamıyor.
            return true;
        }
    }

    private static IEnumerable<int> Parents(int id)
    {
        var started = Started(id);
        for (int i = 0; i < MaxParents && started is not null; i++)
        {
            id = Parent(id);
            // Numara sonradan başka bir sürece verilmiş olabilir; ebeveyn çocuğundan eskidir.
            if (id == 0 || Started(id) is not { } above || above > started)
                yield break;
            started = above;
            yield return id;
        }
    }

    private static DateTime? Started(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return process.StartTime;
        }
        catch (Exception e) when (e is ArgumentException or Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    private static int Parent(int id) => Query(id, handle =>
    {
        var info = new nint[6];
        int size = info.Length * nint.Size;
        var pinned = GCHandle.Alloc(info, GCHandleType.Pinned);
        try
        {
            return NtQueryInformationProcess(handle, 0, pinned.AddrOfPinnedObject(), size, out _) == 0 ? (int)info[5] : 0;
        }
        finally
        {
            pinned.Free();
        }
    });

    private static string? CommandLine(int id) => Query(id, handle =>
    {
        const int CommandLineInformation = 60, Largest = 128 * 1024;
        var buffer = Marshal.AllocHGlobal(Largest);
        try
        {
            if (NtQueryInformationProcess(handle, CommandLineInformation, buffer, Largest, out _) != 0)
                return null;
            // UNICODE_STRING: uzunluk (bayt), kapasite, metnin adresi.
            return Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, nint.Size), (ushort)Marshal.ReadInt16(buffer) / 2);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    });

    private static T? Query<T>(int id, Func<nint, T?> read)
    {
        const int QueryLimited = 0x1000;
        nint handle = OpenProcess(QueryLimited, false, id);
        if (handle == 0)
            return default;
        try
        {
            return read(handle);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(int access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("ntdll.dll")]
    private static partial int NtQueryInformationProcess(nint process, int kind, nint buffer, int size, out int used);
}
