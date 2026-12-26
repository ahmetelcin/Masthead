using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.Privacy;

/// <summary>Bir program mikrofonu veya kamerayı kullanmaya başlayınca çıkan kısa hap.</summary>
public sealed class SensorAlerts
{
    /// <summary>Konuşma programları mikrofonu kısa aralıklarla kapatıp açabilir; her seferinde haber verilmez.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(30);

    private readonly Dictionary<(string App, SensorUse Use), DateTimeOffset> _seen = [];
    private bool _started;

    /// <summary>Her okumada çağrılır. İlk okumada zaten sürenler için haber verilmez.</summary>
    /// <returns>Yeni başlayan yoksa <c>null</c>.</returns>
    public IslandContent? Check(IReadOnlyList<SensorApp> apps, DateTimeOffset now, bool muted = false)
    {
        var fresh = new List<SensorApp>();
        foreach (var app in apps)
        {
            var started = SensorUse.None;
            foreach (var use in new[] { SensorUse.Microphone, SensorUse.Camera }.Where(u => app.Uses.HasFlag(u)))
            {
                if (!_seen.TryGetValue((app.Id, use), out var last) || now - last > Quiet)
                    started |= use;
                _seen[(app.Id, use)] = now;
            }
            if (started != SensorUse.None)
                fresh.Add(app with { Uses = started });
        }
        bool first = !_started;
        _started = true;
        return first || fresh.Count == 0 ? null : PrivacyContent.Started(fresh, muted);
    }
}
