using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace DynamicBaba.App.Platform;

[GeneratedComInterface, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
internal partial interface IShellItem
{
    void BindToHandler(nint context, in Guid handler, in Guid id, out nint result);
    void GetParent(out nint parent);
    void GetDisplayName(uint form, out nint name);
}

[GeneratedComInterface, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
internal partial interface IShellItemImageFactory
{
    void GetImage(ShellSize size, uint flags, out nint bitmap);
}

[StructLayout(LayoutKind.Sequential)]
internal struct ShellSize
{
    public int Width, Height;
}

/// <summary>Uygulama kimliğinden Başlat menüsündeki adı ve ikonu, dosyadan küçük resmini bulur.</summary>
internal static partial class ShellApp
{
    private const int IconSide = 48;
    private const uint IconOnly = 4, ThumbnailOnly = 8;

    /// <summary>Uygulamanın Başlat menüsünde kaydı var mı?</summary>
    public static bool Exists(string appId) =>
        SHCreateItemFromParsingName($@"shell:AppsFolder\{appId}", 0, typeof(IShellItem).GUID, out var item) == 0 && item is not null;

    public static (string Name, byte[]? Icon) Describe(string appId)
    {
        try
        {
            if (SHCreateItemFromParsingName($@"shell:AppsFolder\{appId}", 0, typeof(IShellItem).GUID, out var item) == 0 && item is not null)
                return (Name(item), Image((IShellItemImageFactory)item, IconSide, IconOnly));
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            // Kaydı bozuk uygulama; aşağıda çalışan programa bakılır.
        }
        // Başlat menüsünde olmayan programın kimliği dosya adıdır.
        string name = Path.GetFileNameWithoutExtension(appId);
        var running = Process.GetProcessesByName(name);
        try
        {
            return running.Length > 0 ? AudioSessions.ReadApp(running[0].Id) : (name, null);
        }
        finally
        {
            foreach (var process in running)
                process.Dispose();
        }
    }

    /// <summary>Dosyanın küçük resmi, yoksa türünün simgesi.</summary>
    /// <param name="thumbnailOnly">Yalnızca önizlemesi olan dosyalar (resim, video, belge).</param>
    public static byte[]? FileImage(string path, int side, bool thumbnailOnly = false)
    {
        try
        {
            return SHCreateItemFromParsingName(path, 0, typeof(IShellItem).GUID, out var item) == 0 && item is not null
                ? Image((IShellItemImageFactory)item, side, thumbnailOnly ? ThumbnailOnly : 0) : null;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null; // Önizlemesi yok veya dosya okunamıyor.
        }
    }

    private static string Name(IShellItem item)
    {
        item.GetDisplayName(0, out nint name);
        try
        {
            return Marshal.PtrToStringUni(name) ?? "";
        }
        finally
        {
            Marshal.FreeCoTaskMem(name);
        }
    }

    private static byte[]? Image(IShellItemImageFactory item, int side, uint flags)
    {
        item.GetImage(new ShellSize { Width = side, Height = side }, flags, out nint bitmap);
        try
        {
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
            using var png = new MemoryStream();
            encoder.Save(png);
            return png.ToArray();
        }
        finally
        {
            DeleteObject(bitmap);
        }
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string name, nint context, in Guid id, out IShellItem? item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint handle);
}
