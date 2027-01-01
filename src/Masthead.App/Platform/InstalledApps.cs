using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Masthead.Core.Apps;
using Masthead.Core.State;

namespace Masthead.App.Platform;

[GeneratedComInterface, Guid("70629033-E363-4A28-A567-0DB78006E6D7")]
internal partial interface IEnumShellItems
{
    [PreserveSig]
    int Next(uint count, out IShellItem? item, out uint fetched);
}

/// <summary>Uygulamaların simgeleri; bir kez okunur.</summary>
internal static class AppIcons
{
    private const int Side = 64;

    private static readonly ConcurrentDictionary<string, byte[]> Known = new(StringComparer.OrdinalIgnoreCase);

    public static byte[]? Read(string target)
    {
        if (Known.TryGetValue(target, out var icon))
            return icon;
        // Bulunamayan saklanmaz: çıkarılabilir diskteki uygulama sonra geri gelebilir.
        return ShellApp.FileImage(target, Side) is { } png ? Known[target] = png : null;
    }

    /// <summary>Seçim ekranı kapandı: yalnızca adada duranlarınki kalsın.</summary>
    public static void Keep(IEnumerable<string> targets)
    {
        foreach (string other in Known.Keys.Except(targets, StringComparer.OrdinalIgnoreCase))
            Known.TryRemove(other, out _);
    }
}

/// <summary>Seçilebilecek uygulamalar: Başlat menüsündekiler ve penceresi açık olanlar.</summary>
internal static partial class InstalledApps
{
    private const uint ParentRelativeParsing = 0x80018001;
    private static readonly Guid EnumItems = new("94F60519-2850-4924-AA5A-D15E84868039");

    /// <summary>Başlat menüsünde uygulama olmayan kayıtlar da durur.</summary>
    private static readonly string[] Documents = [".chm", ".htm", ".html", ".txt", ".pdf", ".url", ".rtf", ".md"];

    public static IReadOnlyList<AppPin> Start()
    {
        var found = new List<AppPin>();
        nint handle = 0;
        try
        {
            if (SHCreateItemFromParsingName("shell:AppsFolder", 0, typeof(IShellItem).GUID, out var folder) != 0 || folder is null)
                return [];
            folder.BindToHandler(0, EnumItems, typeof(IEnumShellItems).GUID, out handle);
            unsafe
            {
                var items = ComInterfaceMarshaller<IEnumShellItems>.ConvertToManaged((void*)handle)!;
                while (items.Next(1, out var item, out _) == 0 && item is not null)
                {
                    string id = Text(item, ParentRelativeParsing), name = Text(item, 0);
                    if (name.Length > 0 && id.Length > 0 && !id.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                        && !Documents.Contains(Path.GetExtension(id), StringComparer.OrdinalIgnoreCase) && AppPin.IsValid(AppPin.StartPrefix + id))
                        found.Add(new(name, AppPin.StartPrefix + id));
                }
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            // Okunabilenler gösterilir; dosyadan seçmek her zaman çalışır.
        }
        finally
        {
            if (handle != 0)
                Marshal.Release(handle);
        }
        return [.. found.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static IReadOnlyList<AppPin> Running()
    {
        var found = new List<AppPin>();
        string self = Path.GetFileName(Environment.ProcessPath!);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.MainWindowHandle == 0 || process.MainWindowTitle.Length == 0
                        || GameList.ProgramPath(process.MainWindowHandle) is not { } path || !AppPin.IsValid(path)
                        || Path.GetFileName(path).Equals(self, StringComparison.OrdinalIgnoreCase)
                        || path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase))
                        continue;
                    string file = Path.GetFileNameWithoutExtension(path);
                    // Java'yla açılan programın (ör. Minecraft) dosyası Java'nın kendisidir; adı yalnızca penceresinde yazar.
                    string? name = file.ToLowerInvariant() is "java" or "javaw" ? GameRule.Name(process.MainWindowTitle, file) : FileVersionInfo.GetVersionInfo(path).FileDescription;
                    found.Add(new(string.IsNullOrWhiteSpace(name) ? file : name.Trim(), path));
                }
                catch (Exception e) when (e is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
                {
                    // O sırada kapandı.
                }
            }
        }
        return [.. found.DistinctBy(a => a.Target, StringComparer.OrdinalIgnoreCase).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static string Text(IShellItem item, uint form)
    {
        item.GetDisplayName(form, out nint name);
        try
        {
            return Marshal.PtrToStringUni(name) ?? "";
        }
        finally
        {
            Marshal.FreeCoTaskMem(name);
        }
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string name, nint context, in Guid id, out IShellItem? item);
}
