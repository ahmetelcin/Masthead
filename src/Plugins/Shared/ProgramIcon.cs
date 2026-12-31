using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using Masthead.Core.Content;

namespace Masthead.Progress;

/// <summary>Bir programın dosyasındaki ikonu.</summary>
internal static class ProgramIcon
{
    /// <returns>Dosya yoksa veya okunamıyorsa <c>null</c>.</returns>
    public static IslandIcon? Read(string? program)
    {
        try
        {
            if (!File.Exists(program))
                return null;
            using var icon = Icon.ExtractAssociatedIcon(program);
            using var bitmap = icon?.ToBitmap();
            return bitmap is null ? null : ProgressIcon.Of(bitmap);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or ExternalException)
        {
            return null;
        }
    }
}
