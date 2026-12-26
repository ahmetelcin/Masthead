using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using Masthead.Core.Content;
using Masthead.Progress;

namespace Masthead.Steam;

internal static class GameIcon
{
    /// <summary>Oyunun küçük simgesi, Steam'in önbelleğinde adı 40 haneli olan resimdir.</summary>
    public static IslandIcon? Read(string folder)
    {
        try
        {
            string? file = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.jpg").FirstOrDefault(f => Path.GetFileName(f).Length == 44) : null;
            if (file is null)
                return null;
            using var image = new Bitmap(file);
            return ProgressIcon.Of(image);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or ExternalException)
        {
            return null;
        }
    }
}
