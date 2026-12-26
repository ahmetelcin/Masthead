using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using DynamicBaba.Core.Privacy;

namespace DynamicBaba.App.Platform;

/// <summary>Bütün mikrofonları Windows'un kendi sessize alma düğmesiyle susturur ve açar.</summary>
/// <param name="file">Adanın susturdukları; ada yeniden açılınca da geri açılabilsin. Verilmezse yazılmaz.</param>
internal sealed class Microphones(string? file)
{
    private const int Capture = 1, ActiveDevice = 1, Console = 0;
    private static readonly TimeSpan DeviceAge = TimeSpan.FromSeconds(10);

    private sealed record Saved(string[]? Held, string[]? Owed);

    private readonly Lock _gate = new();
    private readonly IMMDeviceEnumerator _devices = DefaultOutput.CreateEnumerator();
    private readonly MicMute _mute = Load(file);
    private Dictionary<string, IAudioEndpointVolume> _volumes = [];
    private long? _readAt;

    /// <returns>Varsayılan mikrofon susturulmuş mu.</returns>
    /// <exception cref="COMException">Aygıt o anda çıkarıldı.</exception>
    public bool Refresh() => Run(_mute.Step);

    /// <inheritdoc cref="Refresh"/>
    public bool Set(bool mute) => Run(mics => _mute.Set(mute, mics));

    private bool Run(Func<IReadOnlyList<Mic>, IReadOnlyDictionary<string, bool>> decide)
    {
        lock (_gate)
        {
            try
            {
                var mics = Read();
                var changes = decide(mics);
                if (changes.Count == 0)
                    return MicMute.IsMuted(mics);
                Save(); // Önce yazılır: ada tam o anda kapanırsa mikrofon susturulmuş kalmasın.
                foreach (var (id, muted) in changes)
                    _ = _volumes[id].SetMute(muted ? 1 : 0, Guid.Empty);
                return MicMute.IsMuted(Read());
            }
            catch (COMException)
            {
                _readAt = null;
                throw;
            }
        }
    }

    private Mic[] Read()
    {
        if (_readAt is not { } at || Stopwatch.GetElapsedTime(at) > DeviceAge)
        {
            _devices.EnumAudioEndpoints(Capture, ActiveDevice, out var devices);
            var volumes = new Dictionary<string, IAudioEndpointVolume>(StringComparer.Ordinal);
            for (int i = 0, count = devices.GetCount(); i < count; i++)
            {
                var device = devices.Item(i);
                device.Activate(typeof(IAudioEndpointVolume).GUID, 23 /* CLSCTX_ALL */, 0, out object volume);
                volumes[device.GetId()] = (IAudioEndpointVolume)volume;
            }
            _volumes = volumes;
            _readAt = Stopwatch.GetTimestamp();
        }
        string? main = _devices.GetDefaultAudioEndpoint(Capture, Console, out var found) >= 0 ? found?.GetId() : null;
        return [.. _volumes.Select(v => new Mic(v.Key, v.Value.GetMute() != 0, v.Key == main))];
    }

    private static MicMute Load(string? file)
    {
        try
        {
            if (file is not null && File.Exists(file) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(file)) is { } saved)
                return new MicMute(saved.Held ?? [], saved.Owed ?? []);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            // Okunamazsa ada yalnızca varsayılan mikrofonu geri açabilir.
        }
        return new MicMute([], []);
    }

    private void Save()
    {
        if (file is null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(new Saved([.. _mute.Held], [.. _mute.Owed])));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Yazılamasa da susturma çalışır.
        }
    }
}
