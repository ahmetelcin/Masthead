using System.Globalization;
using System.IO;

namespace DynamicBaba.App.Logging;

/// <summary>Basit dosya logu. Log yazamamak uygulamayı etkilemez.</summary>
public static class FileLog
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly Lock Gate = new();
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DynamicBaba", "logs");

    public static void Write(string source, string message, Exception? error = null)
    {
        string line = string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{source}] {message}");
        if (error is not null)
            line += Environment.NewLine + error;

        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, "island.log");
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                    File.Move(path, Path.Combine(Folder, "island.old.log"), overwrite: true);
                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
