using System.Runtime.InteropServices;

namespace DynamicBaba.App.Platform;

/// <summary>Laptop ekranının parlaklığı; değişince Windows haber verir. Harici monitörler bildirmez.</summary>
internal sealed unsafe partial class LaptopBrightness : IDisposable
{
    private const uint DeviceNotifyCallback = 2, SettingChanged = 0x8013;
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

    public void Dispose()
    {
        // Süren çağrının bitmesini bekler; tutamaç ondan sonra bırakılabilir.
        if (_handle != 0)
            _ = PowerSettingUnregisterNotification(_handle);
        _handle = 0;
        if (_self.IsAllocated)
            _self.Free();
    }

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSettingRegisterNotification(in Guid setting, uint flags, in Subscription recipient, out nint handle);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSettingUnregisterNotification(nint handle);
}
