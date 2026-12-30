using Microsoft.Win32;

namespace Masthead.Sensor;

/// <summary>PawnIO'nun kurulan resmî sürümü. Değiştirilmeden dağıtılmasına izin veriliyor: github.com/namazso/PawnIO.Setup/issues/13</summary>
internal static class PawnRelease
{
    public const string Address = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe",
        Sha256 = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";
    public const int Bytes = 3_410_960;
    public static readonly Version Version = new(2, 2, 0);

    private const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";

    /// <summary>Kurulu ve yeterince yeni; eskisini FACEIT engelliyor.</summary>
    public static bool IsInstalled => Version.TryParse(Read("DisplayVersion"), out var installed) && installed >= Version;

    public static string? Read(string name)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.OpenSubKey(Key);
        return key?.GetValue(name) as string;
    }
}
