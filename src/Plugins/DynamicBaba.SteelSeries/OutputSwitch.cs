using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using DynamicBaba.App.Platform;

namespace DynamicBaba.SteelSeries;

/// <summary>
/// Varsayılan çıkışı değiştirir. Windows'un bunun için resmî bir yolu yok; ses değiştirme programlarının
/// kullandığı arayüz kullanılır. Bir güncelleme onu kaldırırsa <see cref="COMException"/> gelir, çıkış olduğu gibi kalır.
/// </summary>
internal static partial class OutputSwitch
{
    private const int Render = 0, Active = 1, NumberType = 19;
    /// <summary>Genel, çoklu ortam ve iletişim: Windows üçünün varsayılanını ayrı tutar.</summary>
    private const int Roles = 3;
    private static readonly PropertyKey FormFactor = new() { Format = new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), Id = 0 };

    /// <summary>Sahipsiz bir sanal aygıtta kalan çıkışları gerçek aygıta geçirir.</summary>
    /// <returns>Geçilen aygıtın adı; bir şey değişmediyse <c>null</c>.</returns>
    public static string? LeaveVirtual(string? last)
    {
        var devices = DefaultOutput.CreateEnumerator();
        var outputs = Read(devices);
        bool fxSoundRuns = IsRunning("FxSound");
        string? moved = null;
        for (int role = 0; role < Roles; role++)
        {
            string? current = devices.GetDefaultAudioEndpoint(Render, role, out var device) == 0 ? device?.GetId() : null;
            if (OutputChoice.Pick(outputs, current, last, fxSoundRuns) is not { } next)
                continue;
            Marshal.ThrowExceptionForHR(CoCreateInstance(new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9"), 0, 23,
                typeof(IPolicyConfig).GUID, out var policy));
            policy.SetDefaultEndpoint(next.Id, role);
            moved = next.Name;
        }
        return moved;
    }

    public static bool IsRunning(string process)
    {
        var found = Process.GetProcessesByName(process);
        foreach (var p in found)
            p.Dispose();
        return found.Length > 0;
    }

    private static List<AudioOutput> Read(IMMDeviceEnumerator devices)
    {
        devices.EnumAudioEndpoints(Render, Active, out var found);
        var outputs = new List<AudioOutput>();
        for (int i = 0, count = found.GetCount(); i < count; i++)
        {
            var device = found.Item(i);
            device.OpenPropertyStore(0, out var store);
            var kind = store.GetValue(FormFactor);
            outputs.Add(new AudioOutput(device.GetId(), DefaultOutput.ReadName(device), kind.Type == NumberType ? (int)kind.Value : -1));
        }
        return outputs;
    }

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
