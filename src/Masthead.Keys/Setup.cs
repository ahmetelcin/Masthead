using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace Masthead.Keys;

/// <summary>
/// Yardımcıyı kurar ve kaldırır; yönetici olarak çalışır. Windows'un her açılışta yeniden onay istememesi için, kullanıcının başlatabildiği
/// ama değiştiremediği bir zamanlanmış görev bırakır. Görev kendiliğinden başlamaz.
/// </summary>
internal static class Setup
{
    public const int Done = 0, Failed = 1;

    // Yönetici olmayanın yazamadığı yer: yetkiyle çalışan dosya sonradan değiştirilemez.
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), KeySignal.Name),
        Program = Path.Combine(Folder, "MastheadKeys.exe"), System32 = Environment.SystemDirectory;

    /// <param name="user">Adayı kullananın güvenlik kimliği. Onayı başka bir yönetici verdiyse yardımcı o kullanıcıda çalışamaz.</param>
    public static int Install(string? user)
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (user is null || identity.User?.Value != user)
            return Failed;
        Directory.CreateDirectory(Folder);
        Close();
        if (!Replace() || !Schedule(user))
            return Failed;
        using var entry = Registry.LocalMachine.CreateSubKey(KeySignal.Entry);
        entry.SetValue("DisplayName", KeySignal.Name);
        entry.SetValue("Publisher", "Ahmet Elçin");
        entry.SetValue("DisplayVersion", typeof(Setup).Assembly.GetName().Version.ToString(3));
        entry.SetValue("InstallLocation", Folder);
        entry.SetValue("UninstallString", $"\"{Program}\" uninstall");
        entry.SetValue("NoModify", 1);
        entry.SetValue("NoRepair", 1);
        return Done;
    }

    private static bool Schedule(string user)
    {
        string path = Path.Combine(Folder, "task.xml");
        // Kullanıcı görevi okur ve başlatır (GRGX); değiştirmek yöneticinin işidir.
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Author>Masthead</Author>
                <Description>Passes the shortcuts chosen in Masthead on to it during games that run as administrator. Started by Masthead.</Description>
                <SecurityDescriptor>D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;{user})</SecurityDescriptor>
              </RegistrationInfo>
              <Principals>
                <Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
              </Settings>
              <Actions Context="Author"><Exec><Command>"{Program}"</Command><Arguments>run</Arguments></Exec></Actions>
            </Task>
            """;
        File.WriteAllText(path, xml, Encoding.Unicode);
        try
        {
            return Tasks($"/create /f /tn \"{KeySignal.Name}\" /xml \"{path}\"") == 0;
        }
        finally
        {
            File.Delete(path);
        }
    }

    public static int Uninstall()
    {
        Close();
        Tasks($"/delete /f /tn \"{KeySignal.Name}\"");
        Registry.LocalMachine.DeleteSubKey(KeySignal.Entry, throwOnMissingSubKey: false);
        // Kaldıran, kurulu dosyanın kendisi olabilir; çalışan dosya silinemez, kapandıktan sonra silinir.
        if (string.Equals(typeof(Setup).Assembly.Location, Program, StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo(Path.Combine(System32, "cmd.exe"), $"/d /c ping -n 3 127.0.0.1 >nul & del \"{Program}\" & rd \"{Folder}\"")
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = System32 })?.Dispose();
            return Done;
        }
        if (File.Exists(Program))
            File.Delete(Program);
        if (Directory.Exists(Folder) && Directory.GetFileSystemEntries(Folder).Length == 0)
            Directory.Delete(Folder);
        return Done;
    }

    /// <summary>Çalışan yardımcı dosyayı kilitler.</summary>
    private static void Close()
    {
        Tasks($"/end /tn \"{KeySignal.Name}\"");
        using var self = Process.GetCurrentProcess();
        foreach (var process in Process.GetProcessesByName("MastheadKeys"))
        {
            using (process)
            {
                try
                {
                    if (process.Id != self.Id && !process.WaitForExit(3000))
                        process.Kill();
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception)
                {
                    // Tam o sırada kapandı.
                }
            }
        }
    }

    private static bool Replace()
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                File.Copy(typeof(Setup).Assembly.Location, Program, overwrite: true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) // Yeni kapanan program bir an daha yazılamaz.
            {
                Thread.Sleep(300);
            }
        }
        return false;
    }

    private static int Tasks(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(System32, "schtasks.exe"), arguments) { UseShellExecute = false, CreateNoWindow = true });
        process.WaitForExit();
        return process.ExitCode;
    }
}
