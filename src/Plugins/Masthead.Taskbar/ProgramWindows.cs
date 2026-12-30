using System.IO;
using System.Runtime.InteropServices;

namespace Masthead.Taskbar;

/// <summary>Görev çubuğu düğmesinin penceresini bulur.</summary>
internal static class ProgramWindows
{
    private const int Owner = 4, ExStyle = -20, ToolWindow = 0x80, AppWindow = 0x40000, Cloaked = 14, CloakedByApp = 1, Restore = 9;
    private const uint QueryLimited = 0x1000;
    private static readonly PropertyKey AppModelId = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);

    public static bool IsInFront(string automationId) =>
        GetForegroundWindow() is var front and not 0 && Find(automationId, [front]) != 0;

    /// <summary>Yalnızca kullanıcının adadaki tıklamasıyla çağrılır.</summary>
    public static bool BringForward(string automationId)
    {
        nint window = Find(automationId, TopWindows());
        if (window == 0)
            return false;
        if (IsIconic(window))
            ShowWindowAsync(window, Restore);
        return SetForegroundWindow(window);
    }

    private static nint Find(string automationId, IEnumerable<nint> windows) =>
        WindowPick.Choose(windows.Select(Info), automationId, AppIcons.PathOf(automationId));

    /// <summary>Görev çubuğunda düğmesi olabilecek pencereler, öndekinden geriye.</summary>
    private static List<nint> TopWindows()
    {
        var windows = new List<nint>();
        EnumWindows((window, _) =>
        {
            long style = GetWindowLongPtr(window, ExStyle);
            if (IsWindowVisible(window)
                && ((style & AppWindow) != 0 || (style & ToolWindow) == 0 && GetWindow(window, Owner) == 0)
                && !(DwmGetWindowAttribute(window, Cloaked, out int cloaked, sizeof(int)) == 0 && cloaked == CloakedByApp))
                windows.Add(window);
            return true;
        }, 0);
        return windows;
    }

    private static WindowInfo Info(nint window)
    {
        var name = new char[256];
        int length = GetClassName(window, name, name.Length);
        var (path, processId) = Process(window);
        return new WindowInfo(window, WindowAppId(window) ?? processId, path, new string(name, 0, length));
    }

    private static (string? Path, string? AppId) Process(nint window)
    {
        _ = GetWindowThreadProcessId(window, out uint id);
        nint process = OpenProcess(QueryLimited, false, id);
        if (process == 0)
            return default;
        try
        {
            var text = new char[1024];
            uint length = (uint)text.Length;
            string? path = QueryFullProcessImageName(process, 0, text, ref length) ? new string(text, 0, (int)length) : null;
            length = (uint)text.Length;
            // Uzunluk sondaki sıfırı da sayar.
            string? appId = GetApplicationUserModelId(process, ref length, text) == 0 && length > 1 ? new string(text, 0, (int)length - 1) : null;
            return (path, appId);
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static string? WindowAppId(nint window)
    {
        if (SHGetPropertyStoreForWindow(window, typeof(IPropertyStore).GUID, out var store) != 0)
            return null;
        try
        {
            if (store.GetValue(AppModelId, out var value) != 0)
                return null;
            string? text = value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : null;
            _ = PropVariantClear(ref value);
            return text;
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PropertyKey(Guid Format, uint Id);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type;
        private readonly ushort _first, _second, _third;
        public nint Pointer;
        private readonly nint _rest;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(in PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(in PropertyKey key, in PropVariant value);
        [PreserveSig] int Commit();
    }

    private delegate bool Visit(nint window, nint data);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(Visit visit, nint data);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, int command);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, [Out] char[] name, int max);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(nint window, int command);

    [DllImport("kernel32.dll")]
    private static extern nint OpenProcess(uint access, bool inherit, uint id);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(nint process, uint flags, [Out] char[] path, ref uint length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(nint process, ref uint length, [Out] char[] id);

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(nint window, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
}
