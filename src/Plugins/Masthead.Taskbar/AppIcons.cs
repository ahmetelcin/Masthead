using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using Masthead.Core.Content;
using Masthead.Progress;

namespace Masthead.Taskbar;

/// <summary>Programın adı ve simgesi. Okunamayan simge yerine sayfanın kendi simgesi kalır.</summary>
internal static class AppIcons
{
    public static (string? Name, IslandIcon? Icon) OfProgram(string automationId)
    {
        try
        {
            if (PathOf(automationId) is not { } path || !File.Exists(path))
                return default;
            string? name = FileVersionInfo.GetVersionInfo(path).FileDescription;
            using var icon = Icon.ExtractAssociatedIcon(path);
            using var bitmap = icon?.ToBitmap();
            return (string.IsNullOrWhiteSpace(name) ? null : name, bitmap is null ? null : ProgressIcon.Of(bitmap));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or ExternalException)
        {
            return default;
        }
    }

    /// <returns>Programın dosyası; yolu belli olmayan uygulamada <c>null</c>.</returns>
    public static string? PathOf(string automationId)
    {
        if (TaskbarText.Program(automationId) is not { } program)
            return null;
        try
        {
            return program.Folder is { } id ? Path.Combine(KnownFolder(id), program.Path) : program.Path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or ExternalException)
        {
            return null;
        }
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
