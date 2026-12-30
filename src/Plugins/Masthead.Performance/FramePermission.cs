using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace Masthead.Performance;

/// <summary>
/// Kare kayıtlarını okuma izni: kullanıcı Windows'un "Performance Log Users" grubuna eklenir. Bir kez yönetici onayı ister,
/// oturum kapatılıp açılınca geçerli olur. Ada yönetici olarak çalıştırılmaz.
/// </summary>
internal sealed class FramePermission(string folder)
{
    private const string Group = "S-1-5-32-559";

    private readonly string _mark = Path.Combine(folder, "frames-allowed");

    /// <summary>Bilgisayar açıldığından beri izin verildi; oturum yenilenince geçerli olacak. Daha eskiyse izin sonradan geri alınmıştır.</summary>
    public bool IsWaiting => File.Exists(_mark) && DateTime.UtcNow - File.GetLastWriteTimeUtc(_mark) < TimeSpan.FromMilliseconds(Environment.TickCount64);

    /// <returns>Kullanıcı onayladı ve grup değişti.</returns>
    /// <exception cref="IOException">İzin verildi, ama verildiği not edilemedi.</exception>
    /// <exception cref="UnauthorizedAccessException">Aynı şekilde.</exception>
    public async Task<bool> AskAsync(CancellationToken ct)
    {
        using var identity = WindowsIdentity.GetCurrent();
        // Yalnızca Windows'un kendi verdiği iki kimlik yazılır. Zaten üyeyse hata sayılmaz.
        string command = $"try {{ Add-LocalGroupMember -SID {Group} -Member {identity.User} -ErrorAction Stop }} "
            + "catch { if ($_.FullyQualifiedErrorId -notlike 'MemberExists*') { exit 1 } }";
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            $"-NoProfile -NonInteractive -Command \"{command}\"") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        try
        {
            using var process = Process.Start(start);
            if (process is null)
                return false;
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            if (process.ExitCode != 0)
                return false;
        }
        catch (Win32Exception)
        {
            return false; // Kullanıcı vazgeçti.
        }
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(_mark, "", ct).ConfigureAwait(false);
        return true;
    }
}
