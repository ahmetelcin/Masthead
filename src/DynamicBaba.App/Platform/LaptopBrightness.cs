using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DynamicBaba.App.Platform;

/// <summary>Laptop ekranının parlaklığı; değişince Windows haber verir. Harici monitörler bildirmez.</summary>
internal sealed unsafe partial class LaptopBrightness : IDisposable
{
    private const uint DeviceNotifyCallback = 2, SettingChanged = 0x8013, Query = 0x230498, Change = 0x23049C;
    private const byte BothPowerSources = 3;
    private static readonly Guid Setting = new("aded5e82-b909-4619-9949-f5d71dac0bcb");

    [StructLayout(LayoutKind.Sequential)]
    private struct Subscription
    {
        public delegate* unmanaged<nint, uint, nint, uint> Callback;
        public nint Context;
    }

    private readonly Action<int> _changed;
    private GCHandle _self;
    private nint _handle;

    /// <param name="changed">Yüzde; kayıttan hemen sonra geçerli değerle de çağrılır.</param>
    public LaptopBrightness(Action<int> changed)
    {
        _changed = changed;
        _self = GCHandle.Alloc(this);
        var subscription = new Subscription { Callback = &OnPower, Context = GCHandle.ToIntPtr(_self) };
        if (PowerSettingRegisterNotification(Setting, DeviceNotifyCallback, subscription, out _handle) != 0)
            _handle = 0;
    }

    [UnmanagedCallersOnly]
    private static uint OnPower(nint context, uint type, nint setting)
    {
        // Ayarın kimliği (16 bayt) ve uzunluğu (4 bayt), ardından değeri gelir.
        const int lengthAt = 16, valueAt = 20;
        if (type == SettingChanged && setting != 0 && Marshal.ReadInt32(setting, lengthAt) >= sizeof(int) && GCHandle.FromIntPtr(context).Target is LaptopBrightness self)
            self._changed(Math.Clamp(Marshal.ReadInt32(setting, valueAt), 0, 100));
        return 0;
    }

    /// <summary>Parlaklığı ayarlanabilen, yani laptopa ait bir ekran var.</summary>
    public static bool CanSet => Use(lcd => DeviceIoControl(lcd, Query, null, 0, new byte[3], 3, out _, 0));

    /// <returns>Ekran kabul etmediyse <c>false</c>.</returns>
    public static bool Set(int percent)
    {
        byte level = (byte)Math.Clamp(percent, 0, 100);
        return Use(lcd => DeviceIoControl(lcd, Change, [BothPowerSources, level, level], 3, null, 0, out _, 0));
    }

    private static bool Use(Func<SafeFileHandle, bool> action)
    {
        const uint readWrite = 0xC0000000, share = 3, openExisting = 3;
        using var lcd = CreateFileW(@"\\.\LCD", readWrite, share, 0, openExisting, 0, 0);
        return !lcd.IsInvalid && action(lcd);
    }

    public void Dispose()
    {
        // Süren çağrının bitmesini bekler; tutamaç ondan sonra bırakılabilir.
        if (_handle != 0)
            _ = PowerSettingUnregisterNotification(_handle);
        _handle = 0;
        if (_self.IsAllocated)
            _self.Free();
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, byte[]? input, int inputLength, byte[]? output, int outputLength, out int written, nint overlapped);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSettingRegisterNotification(in Guid setting, uint flags, in Subscription recipient, out nint handle);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSettingUnregisterNotification(nint handle);
}
