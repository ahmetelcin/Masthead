using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using DynamicBaba.Core.Content;

namespace DynamicBaba.Downloads;

/// <summary>Programın adı ve simgesi. Okunamayan simge yerine sayfanın kendi simgesi kalır.</summary>
internal static class AppIcons
{
    public static (string? Name, IslandIcon? Icon) OfProgram(string automationId)
    {
        try
        {
            if (TaskbarText.Program(automationId) is not { } program)
                return default;
            string path = program.Folder is { } id ? Path.Combine(KnownFolder(id), program.Path) : program.Path;
            if (!File.Exists(path))
                return default;
            string? name = FileVersionInfo.GetVersionInfo(path).FileDescription;
            using var icon = Icon.ExtractAssociatedIcon(path);
            using var bitmap = icon?.ToBitmap();
            return (string.IsNullOrWhiteSpace(name) ? null : name, bitmap is null ? null : Png(bitmap));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or ExternalException)
        {
            return default;
        }
    }

    /// <summary>Oyunun küçük simgesi, Steam'in önbelleğinde adı 40 haneli olan resimdir.</summary>
    public static IslandIcon? OfSteam(string folder)
    {
        try
        {
            string? file = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.jpg").FirstOrDefault(f => Path.GetFileName(f).Length == 44) : null;
            if (file is null)
                return null;
            using var image = new Bitmap(file);
            return Png(image);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or ExternalException)
        {
            return null;
        }
    }

    private static IslandIcon Png(Bitmap bitmap)
    {
        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        return new IslandIcon(Png: png.ToArray());
    }

    private static string KnownFolder(Guid id)
    {
        Marshal.ThrowExceptionForHR(SHGetKnownFolderPath(id, 0, 0, out nint text));
        try
        {
            return Marshal.PtrToStringUni(text)!;
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
        }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
}
