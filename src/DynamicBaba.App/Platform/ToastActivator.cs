using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Xml;
using System.Xml.Linq;
using DynamicBaba.Core.Notifications;
using Microsoft.Win32;

namespace DynamicBaba.App.Platform;

/// <summary>Uygulamanın bildirim tıklamalarını dinlediği COM sınıfı; Windows'un çağırdığıyla aynı.</summary>
[GeneratedComInterface, Guid("53E31837-6600-4A81-9395-75CFFE746F94")]
internal partial interface INotificationActivationCallback
{
    [PreserveSig]
    int Activate([MarshalAs(UnmanagedType.LPWStr)] string appId, [MarshalAs(UnmanagedType.LPWStr)] string arguments, nint inputs, uint count);
}

/// <summary>
/// Bildirime veya düğmesine basılmış gibi davranır: adres açar, uygulamanın kendi sınıfını çağırır ya da
/// uygulamayı başlatır. Yalnızca kullanıcı basınca kullanılmalı.
/// </summary>
internal sealed unsafe partial class ToastActivator
{
    [StructLayout(LayoutKind.Sequential)]
    private struct UserInput
    {
        public char* Key, Value;
    }

    private const uint LocalServer = 4;
    private const ushort VT_LPWSTR = 31, VT_CLSID = 72;
    private static readonly Guid AppUserModel = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

    private readonly Dictionary<string, Guid?> _classes = [];
    private Dictionary<string, Guid>? _shortcuts;

    /// <param name="package">Uygulama paketliyse klasörü.</param>
    /// <returns>Basılınca yapılacak iş; yapılamayacaksa <c>null</c>.</returns>
    public Action? Resolve(string appId, ToastTarget? target, string? package)
    {
        if (target is { Activation: ToastActivation.Uri })
            return () => Start(new ProcessStartInfo(target.Argument) { UseShellExecute = true });
        bool button = target is { Label.Length: > 0 };
        var start = button ? null : Launcher(appId);
        if (target is { Argument.Length: > 0 } && ClassOf(appId, package) is { } type)
            return () =>
            {
                int result = Activate(type, appId, target.Argument);
                if (result < 0 && start is null)
                    Marshal.ThrowExceptionForHR(result);
                if (result < 0)
                    start!();
            };
        return start;
    }

    /// <returns>Yazıyı uygulamaya ileten iş; uygulama almazsa <c>false</c> verir. Desteklemiyorsa <c>null</c>.</returns>
    public Func<string, bool>? Resolve(string appId, ToastReply? reply, string? package) =>
        reply is not null && ClassOf(appId, package) is { } type ? text => Activate(type, appId, reply.Argument, reply.InputId, text) >= 0 : null;

    private static int Activate(Guid type, string appId, string arguments, string? inputId = null, string? text = null)
    {
        int result = CoCreateInstance(type, 0, LocalServer, typeof(INotificationActivationCallback).GUID, out nint pointer);
        if (result < 0)
            return result;
        try
        {
            _ = CoAllowSetForegroundWindow(pointer, 0);
            var callback = (INotificationActivationCallback)new StrategyBasedComWrappers().GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.None);
            fixed (char* key = inputId, value = text)
            {
                var input = new UserInput { Key = key, Value = value };
                return callback.Activate(appId, arguments, inputId is null ? 0 : (nint)(&input), inputId is null ? 0u : 1u);
            }
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }

    /// <summary>Uygulamayı Başlat menüsündeki kaydıyla, o yoksa dosyasıyla açar.</summary>
    private static Action? Launcher(string appId)
    {
        // Paketli uygulama bildirimlerini alt kimliklerle ayırabilir; asıl kaydı "!App"tir.
        int split = appId.IndexOf('!', StringComparison.Ordinal);
        foreach (string id in split < 0 ? [appId] : new[] { appId, appId[..split] + "!App" })
        {
            if (ShellApp.Exists(id))
                return () => Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { $@"shell:AppsFolder\{id}" } });
        }
        string file = appId.Replace('/', '\\');
        return Path.IsPathFullyQualified(file) && file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(file)
            ? () => Start(new ProcessStartInfo(file) { UseShellExecute = true }) : null;
    }

    private static void Start(ProcessStartInfo info) => Process.Start(info)?.Dispose();

    private Guid? ClassOf(string appId, string? package)
    {
        if (!_classes.TryGetValue(appId, out var type))
            _classes[appId] = type = package is not null ? FromManifest(package) : FromRegistry(appId) ?? FromShortcut(appId);
        return type;
    }

    private static Guid? FromManifest(string package)
    {
        try
        {
            return XDocument.Load(Path.Combine(package, "AppxManifest.xml")).Descendants()
                .Select(e => (string?)e.Attribute("ToastActivatorCLSID")).OfType<string>()
                .Select(s => Guid.TryParse(s, out var id) ? id : (Guid?)null).FirstOrDefault();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException)
        {
            return null;
        }
    }

    private static Guid? FromRegistry(string appId)
    {
        using var key = Registry.ClassesRoot.OpenSubKey($@"AppUserModelId\{appId}");
        return Guid.TryParse(key?.GetValue("CustomActivator") as string, out var id) ? id : null;
    }

    /// <summary>Masaüstü uygulamaları sınıflarını Başlat menüsü kısayoluna yazar.</summary>
    private Guid? FromShortcut(string appId)
    {
        _shortcuts ??= ReadShortcuts();
        return _shortcuts.TryGetValue(appId, out var type) ? type : null;
    }

    private static Dictionary<string, Guid> ReadShortcuts()
    {
        var result = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
        {
            string path = Environment.GetFolderPath(folder);
            if (!Directory.Exists(path))
                continue;
            foreach (string file in Directory.EnumerateFiles(path, "*.lnk", options))
            {
                if (SHGetPropertyStoreFromParsingName(file, 0, 0, typeof(IPropertyStore).GUID, out var store) < 0 || store is null)
                    continue;
                if (Read(store, 5, VT_LPWSTR, Marshal.PtrToStringUni) is { Length: > 0 } id
                    && Read(store, 26, VT_CLSID, p => (Guid?)Marshal.PtrToStructure<Guid>(p)) is { } type)
                    result.TryAdd(id, type);
            }
        }
        return result;
    }

    private static T? Read<T>(IPropertyStore store, int id, ushort type, Func<nint, T?> convert)
    {
        var value = store.GetValue(new PropertyKey { Format = AppUserModel, Id = id });
        try
        {
            return value.Type == type ? convert(value.Value) : default;
        }
        finally
        {
            _ = PropVariantClear(ref value);
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid id, out nint instance);

    [LibraryImport("ole32.dll")]
    private static partial int CoAllowSetForegroundWindow(nint instance, nint reserved);

    [LibraryImport("ole32.dll")]
    private static partial int PropVariantClear(ref PropVariant value);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHGetPropertyStoreFromParsingName(string path, nint context, int flags, in Guid id, out IPropertyStore? store);
}
