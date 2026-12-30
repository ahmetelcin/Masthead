using System.Diagnostics;
using System.Globalization;
using Masthead.App.Logging;

namespace Masthead.App.Platform;

/// <summary>
/// Ada zorla kapatılırsa Windows'ta değiştirdiklerini geri alan ikinci süreç. Ada kendisi kapanınca veya çökünce bunu zaten yapar;
/// Görev Yöneticisi'nden kapatılınca yapamaz. Penceresi yoktur, adayla birlikte biter.
/// </summary>
internal sealed class Guard : IDisposable
{
    private const string StartArgument = "--guard", RunArgument = "--guard-run";

    private readonly EventWaitHandle _stop;

    /// <param name="island">Adanın tek kopya kilidinin adı.</param>
    /// <param name="tones">Eski bildirim seslerinin dosyası; <c>null</c> ise seslere dokunulmaz.</param>
    /// <param name="windows">Windows'un balonu ve ses göstergesi de geri getirilir.</param>
    public Guard(string island, string? tones, bool windows)
    {
        _stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopName(island, Environment.ProcessId));
        Launch(StartArgument, Environment.ProcessId.ToString(CultureInfo.InvariantCulture), island, tones ?? "", windows ? "windows" : "");
    }

    private static string StopName(string island, int process) => string.Create(CultureInfo.InvariantCulture, $"{island}.Guard.{process}");

    private static void Launch(params string[] arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments) { UseShellExecute = false })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            FileLog.Write("guard", $"Couldn't start: {e.Message}");
        }
    }

    /// <returns>Bu süreç bekçiydi ve işi bitti.</returns>
    public static bool TryRun(string[] args)
    {
        if (args is [StartArgument, .. var rest])
        {
            // Adanın çocuğu olarak kalırsa "işlem ağacını sonlandır" onu da kapatır.
            Launch([RunArgument, .. rest]);
            return true;
        }
        if (args is not [RunArgument, var id, var island, var tones, var windows])
            return false;
        if (int.TryParse(id, CultureInfo.InvariantCulture, out int process) && !EndedItself(process, island) && !IsOpen(island))
        {
            FileLog.Write("guard", "The island was closed by force; putting Windows back");
            WindowsReset.Restore(tones.Length > 0 ? tones : null, windows.Length > 0);
        }
        return true;
    }

    /// <summary>Ada kapanana kadar bekler.</summary>
    private static bool EndedItself(int id, string island)
    {
        if (!EventWaitHandle.TryOpenExisting(StopName(island, id), out var stop))
            return false; // Bekçi açılırken ada kapanmış.
        using (stop)
        {
            try
            {
                using var process = Process.GetProcessById(id);
                using var ended = new ManualResetEvent(false) { SafeWaitHandle = new(process.SafeHandle.DangerousGetHandle(), ownsHandle: false) };
                WaitHandle.WaitAny([stop, ended]);
            }
            catch (ArgumentException)
            {
                // Çoktan kapanmış.
            }
            return stop.WaitOne(0);
        }
    }

    /// <summary>Ada yeniden açılmışsa Windows artık onundur.</summary>
    private static bool IsOpen(string island)
    {
        if (!Mutex.TryOpenExisting(island, out var mutex))
            return false;
        mutex.Dispose();
        return true;
    }

    /// <summary>Ada her şeyi geri aldı, bekçiye gerek kalmadı.</summary>
    public void Dispose()
    {
        _stop.Set();
        _stop.Dispose();
    }
}
