using System.IO;
using System.Reflection;
using Masthead.Core.Diagnostics;

namespace Masthead.App.Logging;

/// <summary>Çökerken yazılan rapor; kullanıcı gönderene veya silene kadar yalnızca bu bilgisayarda durur.</summary>
/// <param name="path"><c>null</c> ise saklanmaz.</param>
internal sealed class CrashFile(string? path)
{
    private const int MaxLength = 16 * 1024;

    public CrashReport? Report { get; private set; } = Read(path);

    public event Action? Changed;

    /// <summary>Uygulama kapanıyor: burada çıkan hata asıl hatanın önüne geçmesin.</summary>
    public void Write(Exception error)
    {
        try
        {
            string version = typeof(CrashFile).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
            if (path is not null)
                File.WriteAllText(path, CrashReport.Create(error, version, Environment.OSVersion.Version).Serialize());
        }
        catch (Exception e)
        {
            FileLog.Write("app", $"Couldn't write the crash report: {e.GetType().Name}");
        }
    }

    public void Delete()
    {
        Report = null;
        try
        {
            if (path is not null)
                File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("app", $"Couldn't delete the crash report: {e.GetType().Name}");
        }
        Changed?.Invoke();
    }

    private static CrashReport? Read(string? path)
    {
        try
        {
            return path is not null && new FileInfo(path) is { Exists: true, Length: < MaxLength } ? CrashReport.Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
