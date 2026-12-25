using System.IO;
using DynamicBaba.Core.Asus;

namespace DynamicBaba.App.Platform;

internal static class GHelperFile
{
    public const string Name = "config.json";

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GHelper");

    /// <returns>G-Helper kurulu değilse veya dosya o an yazılıyorsa <c>null</c>.</returns>
    public static GHelperConfig? Read()
    {
        try
        {
            // G-Helper aynı anda yazabilsin.
            using var stream = new FileStream(Path.Combine(Folder, Name), FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return GHelperConfig.Parse(reader.ReadToEnd());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
