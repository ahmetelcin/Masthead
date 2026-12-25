using Microsoft.Win32;

namespace DynamicBaba.App.Platform;

/// <summary>Kullanıcıya özel "Windows ile başlat" kaydı.</summary>
public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DynamicBaba";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    /// <summary>Uygulama taşındıysa eski kayıt çalışmaz; bu yüzden yol da karşılaştırılır.</summary>
    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return string.Equals(key?.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
            key.SetValue(ValueName, Command);
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
