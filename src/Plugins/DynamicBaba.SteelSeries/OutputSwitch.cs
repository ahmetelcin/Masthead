using System.Diagnostics;
using System.Runtime.InteropServices;
using DynamicBaba.App.Platform;

namespace DynamicBaba.SteelSeries;

/// <summary>
/// Varsayılan çıkışı değiştirir. Windows bunu desteklemeyi bırakırsa <see cref="COMException"/> gelir, çıkış olduğu gibi kalır.
/// </summary>
internal static class OutputSwitch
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
            OutputDevices.SetDefault(next.Id, role);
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
}
