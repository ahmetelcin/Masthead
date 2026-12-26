using System.IO;
using System.Runtime.InteropServices;
using Masthead.App.Logging;

namespace Masthead.App.Platform;

/// <summary>
/// Kaldırılırken adanın Windows'ta değiştirdiklerini geri alır. Çoğu ada kapanırken zaten geri gelir; ada zorla
/// kapatıldıysa ya da mikrofon susturulmuş kaldıysa bu gerekir.
/// </summary>
internal static class WindowsReset
{
    /// <param name="testFolder">Denemede verilir: ayarlar oradan okunur, Windows'un pencerelerine dokunulmaz.</param>
    public static void Run(string? testFolder)
    {
        string folder = testFolder ?? Path.GetDirectoryName(SettingsFile.DefaultPath)!;
        WindowsTones.Start(Path.Combine(folder, "windows-tones.json"));
        if (testFolder is null)
        {
            WindowsBanner.Release();
            new WindowsFlyout().Dispose();
        }
        try
        {
            new Microphones(Path.Combine(folder, "microphones.json")).Release();
        }
        catch (COMException e)
        {
            FileLog.Write("app", $"Couldn't turn the microphone back on: {e.Message}");
        }
        // Başka klasördeki kopyanın kaydına dokunulmaz.
        if (AutoStart.IsEnabled)
            AutoStart.Set(false);
    }
}
