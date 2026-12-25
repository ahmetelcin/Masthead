using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace DynamicBaba.App.Platform;

[GeneratedComInterface, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
internal partial interface IShellItem
{
    void BindToHandler(nint context, in Guid handler, in Guid id, out nint result);
    void GetParent(out nint parent);
    void GetDisplayName(uint form, out nint name);
}

/// <summary>Medya oturumunun uygulama kimliğinden Başlat menüsündeki adı bulur.</summary>
internal static partial class AppNames
{
    public static string Of(string appId)
    {
        if (SHCreateItemFromParsingName($@"shell:AppsFolder\{appId}", 0, typeof(IShellItem).GUID, out var item) == 0 && item is not null)
        {
            item.GetDisplayName(0, out nint name);
            string? text = Marshal.PtrToStringUni(name);
            Marshal.FreeCoTaskMem(name);
            if (!string.IsNullOrWhiteSpace(text))
                return text;
        }
        return appId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? appId[..^4] : "Diğer";
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string name, nint context, in Guid id, out IShellItem? item);
}
