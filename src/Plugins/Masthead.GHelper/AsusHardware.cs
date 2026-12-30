using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Masthead.GHelper;

/// <summary>
/// ASUS dizüstülerin ısı ve fan sensörleri. Yalnızca okur; mod, fan veya güç ayarı yazmaz.
/// Sensör numaraları G-Helper projesinin bulgularından alındı (bkz. README).
/// </summary>
internal sealed partial class AsusHardware : IDisposable
{
    private const uint ReadCommand = 0x53545344, ControlCode = 0x0022240C, Present = 0x10000;
    private const uint CpuTemperature = 0x00120094, CpuFan = 0x00110013, GpuFan = 0x00110014, MidFan = 0x00110031;

    private readonly NvidiaGpu _gpu = new();
    private SafeFileHandle? _device;

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool DeviceIoControl(SafeFileHandle device, uint code, uint* input, int inputSize,
        uint* output, int outputSize, out int read, nint overlapped);

    /// <returns>ASUS sürücüsü yoksa <c>null</c>.</returns>
    public AsusSensors? Read(GpuQuery query)
    {
        if (!Open())
            return null;
        var (asleep, temperature, stats) = _gpu.Read(query);
        return new AsusSensors(ReadCpuTemperature(), temperature, asleep, Sensor(CpuFan) * 100, Sensor(GpuFan) * 100)
        {
            MidFan = Sensor(MidFan) * 100,
            Gpu = stats,
        };
    }

    /// <summary>Yalnızca işlemci; ekran kartına hiç dokunmaz.</summary>
    public int? ReadCpuTemperature() => Open() && Sensor(CpuTemperature) is > 0 and var cpu ? cpu : null;

    private bool Open()
    {
        _device ??= CreateFileW(@"\\.\ATKACPI", 0xC0000000, 3, 0, 3, 0x80, 0);
        return !_device.IsInvalid;
    }

    /// <returns>Sensör bu modelde yoksa <c>null</c>.</returns>
    private unsafe int? Sensor(uint id)
    {
        uint* input = stackalloc uint[4] { ReadCommand, 8, id, 0 };
        uint* output = stackalloc uint[4];
        // Yanıtın üst yarısı "sensör var", alt yarısı değerdir.
        return DeviceIoControl(_device!, ControlCode, input, 16, output, 16, out _, 0) && (output[0] & Present) != 0
            ? (int)(output[0] & 0xFFFF) : null;
    }

    /// <summary>Panel kapanınca sürücü ve ekran kartı bırakılır; açık tutmak kartı uyanık bırakabilir.</summary>
    public void Dispose()
    {
        _device?.Dispose();
        _device = null;
        _gpu.Dispose();
    }
}

/// <summary>NVIDIA kartının ısısı, yükü, gücü, saati ve belleği. Kart uykudaysa hiçbir şey sormaz, çünkü sormak uyandırır.</summary>
internal sealed partial class NvidiaGpu : IDisposable
{
    private const string PciVendor = "VEN_10DE";
    private static readonly Guid DisplayClass = new("4d36e968-e325-11ce-bfc1-08002be10318");
    private static readonly PropertyKey PowerData = new() { Format = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 32 };

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid Format;
        public int Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Utilization
    {
        public uint Gpu, Memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Memory
    {
        public ulong Total, Free, Used;
    }

    private string? _deviceId;
    private nint _device;
    private bool _started, _failed;

    [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CM_Get_Device_ID_List_SizeW(out int length, string filter, uint flags);

    [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int CM_Get_Device_ID_ListW(string filter, char* buffer, int length, uint flags);

    [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CM_Locate_DevNodeW(out uint node, string id, uint flags);

    [LibraryImport("cfgmgr32.dll")]
    private static unsafe partial int CM_Get_DevNode_PropertyW(uint node, in PropertyKey key, out uint type, int* buffer, ref int size, uint flags);

    [LibraryImport("nvml.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int nvmlInit_v2();

    [LibraryImport("nvml.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int nvmlShutdown();

    [LibraryImport("nvml.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);

    [LibraryImport("nvml.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int nvmlDeviceGetTemperature(nint device, int sensor, out uint temperature);

    [LibraryImport("nvml.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int nvmlDeviceGetUtilizationRates(nint device, out Utilization utilization);

    [LibraryImport("nvml.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int nvmlDeviceGetPowerUsage(nint device, out uint milliwatts);

    [LibraryImport("nvml.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int nvmlDeviceGetClockInfo(nint device, int type, out uint megahertz);

    [LibraryImport("nvml.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int nvmlDeviceGetMemoryInfo(nint device, out Memory memory);

    public (bool Asleep, int? Temperature, GpuStats? Stats) Read(GpuQuery query)
    {
        if (query == GpuQuery.None)
        {
            Dispose();
            return default;
        }
        // Eco'da açılan bilgisayarda kart sonradan belirir; bulunana dek yeniden aranır.
        _deviceId ??= Find();
        if (_deviceId is null || CM_Locate_DevNodeW(out uint node, _deviceId, 0) != 0)
        {
            // Kart yok veya G-Helper'ın Eco modunda tamamen kapalı; geri gelince yeniden denenir.
            Dispose();
            _failed = false;
            return default;
        }
        if (!IsAwake(node))
        {
            Dispose();
            return (true, null, null);
        }
        if (_failed)
            return default;
        try
        {
            if (!_started)
            {
                if (nvmlInit_v2() != 0)
                    return Fail();
                _started = true;
                if (nvmlDeviceGetHandleByIndex_v2(0, out _device) != 0)
                    return Fail();
            }
            int? heat = query.HasFlag(GpuQuery.Temperature) && nvmlDeviceGetTemperature(_device, 0, out uint temperature) == 0
                ? (int)temperature : null;
            return (false, heat, ReadStats(query));
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return Fail();
        }
    }

    /// <summary>Kartın uyanık olduğu görüldükten sonra çağrılır. Desteklenmeyen değer boş kalır.</summary>
    private GpuStats ReadStats(GpuQuery query)
    {
        int? load = query.HasFlag(GpuQuery.Load) && nvmlDeviceGetUtilizationRates(_device, out var rates) == 0
            ? (int)Math.Min(rates.Gpu, 100) : null;
        double? watts = query.HasFlag(GpuQuery.Power) && nvmlDeviceGetPowerUsage(_device, out uint milliwatts) == 0
            ? milliwatts / 1000.0 : null;
        int? clock = query.HasFlag(GpuQuery.Clock) && nvmlDeviceGetClockInfo(_device, 0, out uint megahertz) == 0
            ? (int)megahertz : null;
        Memory memory = default;
        bool known = query.HasFlag(GpuQuery.Memory) && nvmlDeviceGetMemoryInfo(_device, out memory) == 0;
        int? memoryClock = clock is not null && nvmlDeviceGetClockInfo(_device, 2, out megahertz) == 0 ? (int)megahertz : null;
        return new GpuStats(load, watts, known ? (long)memory.Used : null, known ? (long)memory.Total : null, clock) { MemoryClockMhz = memoryClock };
    }

    private (bool, int?, GpuStats?) Fail()
    {
        Dispose();
        _failed = true;
        return default;
    }

    private static unsafe string? Find()
    {
        const uint ByClass = 0x200, OnlyPresent = 0x100;
        string filter = DisplayClass.ToString("B");
        if (CM_Get_Device_ID_List_SizeW(out int length, filter, ByClass | OnlyPresent) != 0 || length <= 1)
            return null;
        var buffer = new char[length];
        fixed (char* p = buffer)
        {
            if (CM_Get_Device_ID_ListW(filter, p, length, ByClass | OnlyPresent) != 0)
                return null;
        }
        return new string(buffer).Split('\0').FirstOrDefault(id => id.Contains(PciVendor, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Windows'un bildiği son güç durumu; karta erişmez.</summary>
    private static unsafe bool IsAwake(uint node)
    {
        const int FullPower = 1; // PowerDeviceD0
        int* data = stackalloc int[64];
        int size = 64 * sizeof(int);
        return CM_Get_DevNode_PropertyW(node, PowerData, out _, data, ref size, 0) == 0 && data[1] == FullPower;
    }

    public void Dispose()
    {
        if (_started)
            nvmlShutdown();
        _started = false;
    }
}
