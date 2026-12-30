using System.Runtime.InteropServices;

namespace Masthead.Performance;

/// <param name="Id">Windows'un kart kimliği (LUID); bilgisayar yeniden başlayınca değişir.</param>
internal sealed record GpuAdapter(long Id, string Name)
{
    public bool IsNvidia => Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Kartların adı, sıcaklığı ve fanı; her markada Windows'un kendi arayüzünden.</summary>
internal static partial class WindowsGpus
{
    private const int MaxAdapters = 32, RegistryInfo = 8, PerformanceData = 62, NameLength = 260;

    [StructLayout(LayoutKind.Sequential)]
    private struct Adapter
    {
        public uint Handle, Low;
        public int High;
        public uint Sources;
        public int Precise;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Adapters
    {
        public uint Count;
        public Adapter* List;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Question
    {
        public uint Handle;
        public int Type;
        public void* Data;
        public int Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Opening
    {
        public uint Low;
        public int High;
        public uint Handle;
    }

    /// <summary>Güç binde bir, sıcaklık onda bir derecedir.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Performance
    {
        public uint Index;
        public ulong MemoryClock, MaxMemoryClock, MaxMemoryClockOverclocked, MemoryBandwidth, PcieBandwidth;
        public uint Fan, Power, Temperature;
        public byte PowerState;
    }

    [LibraryImport("gdi32.dll")]
    private static unsafe partial int D3DKMTEnumAdapters2(Adapters* adapters);

    [LibraryImport("gdi32.dll")]
    private static partial int D3DKMTOpenAdapterFromLuid(ref Opening opening);

    [LibraryImport("gdi32.dll")]
    private static unsafe partial int D3DKMTQueryAdapterInfo(Question* question);

    [LibraryImport("gdi32.dll")]
    private static partial int D3DKMTCloseAdapter(in uint handle);

    public static unsafe IReadOnlyList<GpuAdapter> List()
    {
        var found = new List<GpuAdapter>();
        var list = stackalloc Adapter[MaxAdapters];
        var adapters = new Adapters { Count = MaxAdapters, List = list };
        if (D3DKMTEnumAdapters2(&adapters) != 0)
            return found;
        char* text = stackalloc char[NameLength * 4];
        for (int i = 0; i < adapters.Count; i++)
        {
            var question = new Question { Handle = list[i].Handle, Type = RegistryInfo, Data = text, Size = NameLength * 4 * sizeof(char) };
            if (D3DKMTQueryAdapterInfo(&question) == 0)
            {
                var name = new ReadOnlySpan<char>(text, NameLength);
                int end = name.IndexOf('\0');
                string shown = name[..(end < 0 ? NameLength : end)].Trim().ToString();
                // Yazılımla çizen sanal kart.
                if (shown.Length > 0 && !shown.StartsWith("Microsoft Basic", StringComparison.OrdinalIgnoreCase))
                    found.Add(new((long)list[i].High << 32 | list[i].Low, shown));
            }
            _ = D3DKMTCloseAdapter(list[i].Handle);
        }
        return found;
    }

    /// <summary>Kartın sürücüsü bildirmiyorsa değerler <c>null</c>.</summary>
    public static unsafe (float? Temperature, float? Fan) Read(GpuAdapter adapter)
    {
        var opening = new Opening { Low = (uint)adapter.Id, High = (int)(adapter.Id >> 32) };
        if (D3DKMTOpenAdapterFromLuid(ref opening) != 0)
            return default;
        var data = new Performance();
        var question = new Question { Handle = opening.Handle, Type = PerformanceData, Data = &data, Size = sizeof(Performance) };
        int result = D3DKMTQueryAdapterInfo(&question);
        _ = D3DKMTCloseAdapter(opening.Handle);
        return result == 0 ? (data.Temperature > 0 ? data.Temperature / 10f : null, data.Fan > 0 ? data.Fan : null) : default;
    }
}
