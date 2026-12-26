using System.Runtime.InteropServices;

namespace DynamicBaba.App.Platform;

/// <summary>Windows'un "Rahatsız etmeyin" durumu. Resmî bir sorgusu yok; okunamazsa kapalı sayılır.</summary>
internal static partial class DoNotDisturb
{
    private const ulong QuietHoursProfile = 0x0D83063EA3BF1C75;

    /// <summary>0 kapalı, 1 yalnızca öncelikliler, 2 yalnızca alarmlar.</summary>
    public static bool IsOn
    {
        get
        {
            ulong name = QuietHoursProfile;
            uint size = sizeof(uint);
            return NtQueryWnfStateData(name, 0, 0, out _, out uint profile, ref size) == 0 && size == sizeof(uint) && profile != 0;
        }
    }

    [LibraryImport("ntdll.dll")]
    private static partial int NtQueryWnfStateData(in ulong name, nint type, nint scope, out uint change, out uint data, ref uint size);
}
