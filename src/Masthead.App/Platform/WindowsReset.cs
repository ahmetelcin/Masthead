using System.IO;
using System.Runtime.InteropServices;
using Masthead.App.Logging;
using Masthead.Core.Plugins;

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
        Restore(Path.Combine(folder, "windows-tones.json"), windows: testFolder is null);
        try
        {
            new Microphones(Path.Combine(folder, "microphones.json")).Release();
        }
        catch (COMException e)
        {
            FileLog.Write("app", $"Couldn't turn the microphone back on: {e.Message}");
        }
        CleanPlugins(folder);
        // Başka klasördeki kopyanın kaydına dokunulmaz.
        if (AutoStart.IsEnabled)
            AutoStart.Set(false);
    }

    /// <summary>Eklentilerin başka programların ayarına yazdıkları.</summary>
    private static void CleanPlugins(string folder)
    {
        string plugins = Path.Combine(folder, "plugins");
        var trust = new PluginTrust(new SettingsFile(Path.Combine(folder, "settings.json")).Load()?.PluginHashes ?? new Dictionary<string, string>(), []);
        foreach (var plugin in PluginLoader.Scan(plugins, []).Where(p => p.Error is null))
            Task.Run(() => PluginLoader.CleanUpAsync(plugins, plugin.Manifest!, trust, m => FileLog.Write("plugins", m))).Wait();
    }

    /// <summary>Yalnızca görünüm ve ses. Susturulmuş mikrofon, kullanıcı fark etmeden açılmasın diye öyle bırakılır.</summary>
    /// <param name="tones">Eski bildirim seslerinin dosyası.</param>
    /// <param name="windows">Windows'un balonu ve ses göstergesi de geri gelir.</param>
    public static void Restore(string? tones, bool windows)
    {
        WindowsTones.Start(tones);
        if (!windows)
            return;
        WindowsBanner.Release();
        WindowsFlyout.Show();
    }
}
