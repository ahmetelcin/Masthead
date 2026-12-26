using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using DynamicBaba.Core.Controls;

namespace DynamicBaba.App.Platform;

/// <summary>
/// Ses çıkışlarını listeler ve varsayılanı değiştirir. Değiştirmenin resmî bir yolu yok; ses değiştirme programlarının
/// kullandığı arayüz kullanılır. Bir güncelleme onu kaldırırsa <see cref="COMException"/> gelir, çıkış olduğu gibi kalır.
/// </summary>
internal static partial class OutputDevices
{
    private const int Render = 0, Active = 1, Console = 0, Multimedia = 1, Communications = 2;

    public static IReadOnlyList<OutputDevice> Read()
    {
        var devices = DefaultOutput.CreateEnumerator();
        string? current = Default(devices, Multimedia);
        devices.EnumAudioEndpoints(Render, Active, out var found);
        var outputs = new List<OutputDevice>();
        for (int i = 0, count = found.GetCount(); i < count; i++)
        {
            var device = found.Item(i);
            string id = device.GetId();
            outputs.Add(new(id, DefaultOutput.ReadName(device), id == current));
        }
        return outputs;
    }

    public static void Select(string id)
    {
        var devices = DefaultOutput.CreateEnumerator();
        // Görüşme için ayrı bir aygıt seçildiyse (ör. Sonar Chat) o yerinde kalır.
        bool same = Default(devices, Communications) == Default(devices, Multimedia);
        SetDefault(id, Console);
        SetDefault(id, Multimedia);
        if (same)
            SetDefault(id, Communications);
    }

    /// <param name="role">Genel, çoklu ortam veya iletişim: Windows üçünün varsayılanını ayrı tutar.</param>
    public static void SetDefault(string id, int role)
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9"), 0, 23, typeof(IPolicyConfig).GUID, out var policy));
        policy.SetDefaultEndpoint(id, role);
    }

    private static string? Default(IMMDeviceEnumerator devices, int role) => devices.GetDefaultAudioEndpoint(Render, role, out var device) == 0 ? device?.GetId() : null;

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid id, out IPolicyConfig instance);

    /// <summary>Yalnızca son işlev çağrılır; öncekiler sırayı tutar.</summary>
    [GeneratedComInterface, Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
    internal partial interface IPolicyConfig
    {
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
