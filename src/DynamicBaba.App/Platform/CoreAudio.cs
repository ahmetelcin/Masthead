using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace DynamicBaba.App.Platform;

[GeneratedComInterface, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
internal partial interface IMMDeviceEnumerator
{
    void EnumAudioEndpoints(int flow, uint stateMask, out IMMDeviceCollection devices);
    [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice? device);
    void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    void RegisterEndpointNotificationCallback(IMMNotificationClient client);
    void UnregisterEndpointNotificationCallback(IMMNotificationClient client);
}

[GeneratedComInterface, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
internal partial interface IMMDeviceCollection
{
    int GetCount();
    IMMDevice Item(int index);
}

[GeneratedComInterface, Guid("D666063F-1587-4E43-81F1-B948E807363F")]
internal partial interface IMMDevice
{
    void Activate(in Guid id, uint context, nint parameters, [MarshalAs(UnmanagedType.Interface)] out object result);
    void OpenPropertyStore(uint access, out IPropertyStore store);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetId();
}

[GeneratedComInterface, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
internal partial interface IPropertyStore
{
    int GetCount();
    PropertyKey GetAt(int index);
    PropVariant GetValue(in PropertyKey key);
}

[GeneratedComInterface, Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
internal partial interface IAudioEndpointVolume
{
    void RegisterControlChangeNotify(IAudioEndpointVolumeCallback callback);
    void UnregisterControlChangeNotify(IAudioEndpointVolumeCallback callback);
    int GetChannelCount();
    void SetMasterVolumeLevel(float decibels, in Guid context);
    void SetMasterVolumeLevelScalar(float level, in Guid context);
    float GetMasterVolumeLevel();
    float GetMasterVolumeLevelScalar();
    void SetChannelVolumeLevel(int channel, float decibels, in Guid context);
    void SetChannelVolumeLevelScalar(int channel, float level, in Guid context);
    float GetChannelVolumeLevel(int channel);
    float GetChannelVolumeLevelScalar(int channel);
    [PreserveSig] int SetMute(int muted, in Guid context); // Zaten o durumdaysa S_FALSE döner.
    int GetMute();
}

[GeneratedComInterface, Guid("657804FA-D6AD-4496-8A60-352752AF4F89")]
internal partial interface IAudioEndpointVolumeCallback
{
    void OnNotify(nint data);
}

[GeneratedComInterface, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0")]
internal partial interface IMMNotificationClient
{
    void OnDeviceStateChanged(nint id, uint state);
    void OnDeviceAdded(nint id);
    void OnDeviceRemoved(nint id);
    void OnDefaultDeviceChanged(int flow, int role, nint id);
    void OnPropertyValueChanged(nint id, PropertyKey key);
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey
{
    public Guid Format;
    public int Id;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropVariant
{
    public ushort Type, Reserved1, Reserved2, Reserved3;
    public nint Value, Value2;
}

/// <summary>Varsayılan çıkış aygıtının sesi. Değişince haber verir; yoklamaz.</summary>
/// <param name="changed">Windows'un ses thread'inde çağrılır, kısa sürmeli.</param>
internal sealed partial class DefaultOutput(Action changed) : IDisposable
{
    private const int Render = 0, Multimedia = 1, StringType = 31;
    private static readonly PropertyKey FriendlyName = new() { Format = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };

    private readonly IMMDeviceEnumerator _devices = CreateEnumerator();
    private readonly Callback _callback = new(changed);
    private IAudioEndpointVolume? _volume;
    private string? _id;
    private bool _listening;

    /// <summary>Aygıt adı; ses çıkışı yoksa <c>null</c>.</summary>
    public string? Name { get; private set; }

    public (double Level, bool Muted) Read() =>
        _volume is { } v ? (Math.Clamp(v.GetMasterVolumeLevelScalar(), 0, 1), v.GetMute() != 0) : (0, false);

    public void SetLevel(double level) => _volume?.SetMasterVolumeLevelScalar((float)level, Guid.Empty);

    public void SetMuted(bool muted) => _volume?.SetMute(muted ? 1 : 0, Guid.Empty);

    /// <summary>Varsayılan aygıt değiştiyse yenisine bağlanır.</summary>
    public void Refresh()
    {
        if (!_listening)
        {
            _devices.RegisterEndpointNotificationCallback(_callback);
            _listening = true;
        }
        if (_devices.GetDefaultAudioEndpoint(Render, Multimedia, out var device) != 0 || device is null)
        {
            Unbind();
            return;
        }
        string id = device.GetId();
        if (id == _id)
            return;
        Unbind();
        device.Activate(typeof(IAudioEndpointVolume).GUID, 23 /* CLSCTX_ALL */, 0, out object result);
        var volume = (IAudioEndpointVolume)result;
        volume.RegisterControlChangeNotify(_callback);
        (_volume, _id, Name) = (volume, id, ReadName(device));
    }

    private void Unbind()
    {
        try
        {
            _volume?.UnregisterControlChangeNotify(_callback);
        }
        catch (COMException)
        {
            // Aygıt çıkarılmış.
        }
        (_volume, _id, Name) = (null, null, null);
    }

    internal static string ReadName(IMMDevice device)
    {
        device.OpenPropertyStore(0, out var store);
        var value = store.GetValue(FriendlyName);
        try
        {
            return value.Type == StringType ? Marshal.PtrToStringUni(value.Value) ?? "" : "";
        }
        finally
        {
            PropVariantClear(ref value);
        }
    }

    internal static IMMDeviceEnumerator CreateEnumerator()
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), 0, 23,
            typeof(IMMDeviceEnumerator).GUID, out var devices));
        return devices;
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid id, out IMMDeviceEnumerator instance);

    [LibraryImport("ole32.dll")]
    private static partial int PropVariantClear(ref PropVariant value);

    public void Dispose()
    {
        Unbind();
        if (_listening)
            _devices.UnregisterEndpointNotificationCallback(_callback);
    }

    [GeneratedComClass]
    internal sealed partial class Callback(Action changed) : IAudioEndpointVolumeCallback, IMMNotificationClient
    {
        public void OnNotify(nint data) => changed();

        public void OnDefaultDeviceChanged(int flow, int role, nint id)
        {
            if (flow == Render && role == Multimedia)
                changed();
        }

        public void OnDeviceStateChanged(nint id, uint state) { }
        public void OnDeviceAdded(nint id) { }
        public void OnDeviceRemoved(nint id) { }
        public void OnPropertyValueChanged(nint id, PropertyKey key) { }
    }
}

/// <summary>
/// Adı verilen koşula uyan çıkış aygıtlarının sesini dinler. Sonar kanal sesini değiştirince kendi
/// sanal aygıtının sesini de değiştirir; böylece yoklamadan haber alınır.
/// </summary>
/// <param name="changed">Windows'un ses thread'inde çağrılır, kısa sürmeli.</param>
internal sealed class OutputWatch(Func<string, bool> matches, Action changed) : IDisposable
{
    private const int Render = 0, Active = 1;

    private readonly IMMDeviceEnumerator _devices = DefaultOutput.CreateEnumerator();
    private readonly DefaultOutput.Callback _callback = new(changed);
    private readonly Dictionary<string, IAudioEndpointVolume> _volumes = [];

    /// <summary>Yeni aygıtları dinlemeye başlar, kalkanları bırakır.</summary>
    public void Refresh()
    {
        _devices.EnumAudioEndpoints(Render, Active, out var found);
        var present = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0, count = found.GetCount(); i < count; i++)
        {
            var device = found.Item(i);
            string id = device.GetId();
            if (_volumes.ContainsKey(id))
            {
                present.Add(id);
                continue;
            }
            if (!matches(DefaultOutput.ReadName(device)))
                continue;
            device.Activate(typeof(IAudioEndpointVolume).GUID, 23 /* CLSCTX_ALL */, 0, out object result);
            var volume = (IAudioEndpointVolume)result;
            volume.RegisterControlChangeNotify(_callback);
            _volumes[id] = volume;
            present.Add(id);
        }
        foreach (string gone in _volumes.Keys.Except(present).ToArray())
            Release(gone);
    }

    private void Release(string id)
    {
        _volumes.Remove(id, out var volume);
        try
        {
            volume!.UnregisterControlChangeNotify(_callback);
        }
        catch (COMException)
        {
            // Aygıt çıkarılmış.
        }
    }

    public void Dispose()
    {
        foreach (string id in _volumes.Keys.ToArray())
            Release(id);
    }
}
