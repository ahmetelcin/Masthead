using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Masthead.Sensor;

/// <summary>Hizmeti ve gerekirse PawnIO'yu kurar, kaldırır. Yönetici olarak çalışır.</summary>
internal static class Setup
{
    public const int Done = 0, Failed = 1, NeedsRestart = 3010;

    private const string Name = "Masthead Sensor", Entry = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + HeatSignal.Service, OwnsDriver = "InstalledPawnIO";
    /// <summary>Yönetici ve sistem yönetir; oturum açan kullanıcı yalnızca başlatır ve durumuna bakar.</summary>
    private const string Access = "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)";

    // Yönetici olmayanın yazamadığı yer: hizmetin dosyası sonradan değiştirilemez.
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Name),
        Program = Path.Combine(Folder, "MastheadSensor.exe"), System32 = Environment.SystemDirectory;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileExW(string from, string? to, uint flags);

    /// <param name="driver">İndirilmiş PawnIO kurulumu; <c>null</c> ise kurulu olan kullanılır.</param>
    public static int Install(string? driver)
    {
        Directory.CreateDirectory(Folder);
        int result = Done;
        if (!PawnRelease.IsInstalled)
        {
            if (driver is null)
                return Failed;
            result = InstallDriver(driver);
            if (result == Failed)
                return Failed;
            // Sonraki adım olmasa da yazılır: kaldırırken sürücüyü de sorabilmek için.
            using var owner = Registry.LocalMachine.CreateSubKey(Entry);
            owner.SetValue(OwnsDriver, 1);
        }
        Control("stop " + HeatSignal.Service);
        if (!Replace())
            return Failed;
        string options = $"binPath= \"\\\"{Program}\\\" service\" start= demand obj= LocalSystem DisplayName= \"{Name}\"";
        if (Control($"create {HeatSignal.Service} {options}") != 0 && Control($"config {HeatSignal.Service} {options}") != 0)
            return Failed;
        Control($"description {HeatSignal.Service} \"Reads the processor's temperature for Masthead. Runs only while Masthead is open.\"");
        if (Control($"privs {HeatSignal.Service} SeChangeNotifyPrivilege/SeCreateGlobalPrivilege") != 0 || Control($"sdset {HeatSignal.Service} {Access}") != 0)
        {
            Control("delete " + HeatSignal.Service);
            return Failed;
        }
        using var entry = Registry.LocalMachine.CreateSubKey(Entry);
        entry.SetValue("DisplayName", Name);
        entry.SetValue("Publisher", "Ahmet Elçin");
        entry.SetValue("DisplayVersion", typeof(Setup).Assembly.GetName().Version.ToString(3));
        entry.SetValue("InstallLocation", Folder);
        entry.SetValue("UninstallString", $"\"{Program}\" uninstall");
        entry.SetValue("NoModify", 1);
        entry.SetValue("NoRepair", 1);
        return result;
    }

    private static int InstallDriver(string source)
    {
        // Önce kopyalanır: denetlenen dosya ile çalıştırılan aynı olmalı.
        string copy = Path.Combine(Folder, "PawnIO_setup.exe");
        try
        {
            File.Copy(source, copy, overwrite: true);
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(copy))
            {
                if (BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "") != PawnRelease.Sha256)
                    return Failed;
            }
            int code = Run(copy, "-install -silent");
            return code == NeedsRestart ? NeedsRestart : PawnRelease.IsInstalled ? Done : Failed;
        }
        finally
        {
            File.Delete(copy);
        }
    }

    /// <summary>Duran hizmetin dosyası birkaç saniye daha kilitli kalabilir.</summary>
    private static bool Replace()
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                File.Copy(typeof(Setup).Assembly.Location, Program, overwrite: true);
                return true;
            }
            catch (IOException)
            {
                Thread.Sleep(500);
            }
        }
        return false;
    }

    public static int Uninstall()
    {
        Control("stop " + HeatSignal.Service);
        Control("delete " + HeatSignal.Service);
        bool ownsDriver;
        using (var entry = Registry.LocalMachine.OpenSubKey(Entry))
            ownsDriver = entry?.GetValue(OwnsDriver) is not null;
        Registry.LocalMachine.DeleteSubKey(Entry, throwOnMissingSubKey: false);
        Clear();
        if (ownsDriver && PawnRelease.Read("UninstallString") is { Length: > 0 } remove && Ask())
        {
            Run(Path.Combine(System32, "cmd.exe"), $"/s /c \"{remove}\"");
            // Kaldırıcısından vazgeçildiyse kayıt durur, sürücüye dokunulmaz.
            if (PawnRelease.Read("UninstallString") is null)
                ClearDriver();
        }
        return Done;
    }

    /// <summary>PawnIO'nun kaldırıcısı sürücüyü durdurur ama paketini bırakır (2.2.0). Hizmet kaydını Windows sonraki açılışta siler.</summary>
    private static void ClearDriver()
    {
        using var service = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF");
        foreach (string package in DriverPackage.Find(service?.GetValue("Owners"), folder))
            Run(Path.Combine(System32, "pnputil.exe"), $"/delete-driver {package} /uninstall");
    }

    /// <summary>Çalışan dosya silinemez ama taşınabilir; kalıntısını Windows sonraki açılışta siler.</summary>
    private static void Clear()
    {
        if (File.Exists(Program))
        {
            string aside = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", Guid.NewGuid().ToString("N") + ".tmp");
            for (int attempt = 0; attempt < 20 && !MoveFileExW(Program, aside, 0); attempt++)
                Thread.Sleep(500);
            MoveFileExW(aside, null, 4);
        }
        if (Directory.Exists(Folder) && Directory.GetFileSystemEntries(Folder).Length == 0)
            Directory.Delete(Folder);
    }

    private static bool Ask()
    {
        string text = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr"
            ? "PawnIO sürücüsü de kaldırılsın mı?\n\nFan veya ışık programların onu kullanıyor olabilir."
            : "Do you also want to remove the PawnIO driver?\n\nYour fan or lighting programs may be using it.";
        return MessageBox.Show(text, Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private static int Control(string arguments) => Run(Path.Combine(System32, "sc.exe"), arguments);

    private static int Run(string program, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false, CreateNoWindow = true });
        process.WaitForExit();
        return process.ExitCode;
    }
}
