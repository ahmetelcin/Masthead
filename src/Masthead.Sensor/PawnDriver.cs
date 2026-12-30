using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Masthead.Sensor;

/// <summary>PawnIO sürücüsüne yüklenmiş tek modül. Modülün yalnızca okuyan iki işlevi çağrılır.</summary>
internal sealed class PawnDriver : IDisposable
{
    private const uint Type = 41394u << 16, Load = Type | 0x821 << 2, Execute = Type | 0x841 << 2;
    private const int NameLength = 32;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, byte[]? output, int outputSize, out int returned, IntPtr overlapped);

    private readonly SafeFileHandle _device;

    /// <exception cref="Win32Exception">Sürücü kurulu değil veya modül bu işlemciyi desteklemiyor.</exception>
    public PawnDriver(string module)
    {
        _device = CreateFileW(@"\\?\GLOBALROOT\Device\PawnIO", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (_device.IsInvalid)
            throw new Win32Exception();
        using var resource = typeof(PawnDriver).Assembly.GetManifestResourceStream(module);
        using var code = new MemoryStream();
        resource!.CopyTo(code);
        if (DeviceIoControl(_device, Load, code.ToArray(), (int)code.Length, null, 0, out _, IntPtr.Zero))
            return;
        var error = new Win32Exception();
        _device.Dispose();
        throw error;
    }

    /// <param name="register">İşlemcinin özel yazmacı.</param>
    public ulong? ReadMsr(uint register) => Call("ioctl_read_msr", register);

    /// <param name="address">AMD'nin iç yol adresi.</param>
    public ulong? ReadSmn(uint address) => Call("ioctl_read_smn", address);

    private ulong? Call(string function, uint argument)
    {
        byte[] input = new byte[NameLength + sizeof(long)], output = new byte[sizeof(long)];
        Encoding.ASCII.GetBytes(function, 0, function.Length, input, 0);
        BitConverter.GetBytes((long)argument).CopyTo(input, NameLength);
        return DeviceIoControl(_device, Execute, input, input.Length, output, output.Length, out int returned, IntPtr.Zero) && returned == output.Length
            ? BitConverter.ToUInt64(output, 0) : null;
    }

    public void Dispose() => _device.Dispose();
}
