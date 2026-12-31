using Masthead.Core.Content;
using Masthead.Core.Languages;

namespace Masthead.Core.Privacy;

/// <summary>Mikrofonu veya kamerayı o an kullanan program.</summary>
public sealed record SensorApp(string Id, string Name, SensorUse Uses, byte[]? Icon = null);

/// <summary>Kullanım sürerken duran sayfa; kapalı adadaki noktalar da buradan gelir.</summary>
public static class PrivacyContent
{
    public const string ModuleId = "privacy", ContentId = "sensors", StartedId = "started";
    public const string MuteAction = "mute", UnmuteAction = "unmute", MicrophoneAccess = "access-microphone", CameraAccess = "access-camera";

    public static ContentKey Page { get; } = new(ModuleId, ContentId);

    /// <summary>İkisini de kullanan program tek satır olur.</summary>
    public static IReadOnlyList<SensorApp> Merge(IEnumerable<SensorApp> uses) =>
        [.. uses.GroupBy(u => u.Id, StringComparer.Ordinal)
            .Select(g => g.First() with { Uses = g.Aggregate(SensorUse.None, (all, u) => all | u.Uses) })
            .Where(a => a.Uses != SensorUse.None).OrderBy(a => a.Name, StringComparer.CurrentCulture)];

    /// <returns>Kullanan yoksa ve mikrofon açıksa <c>null</c>.</returns>
    public static IslandContent? Build(IReadOnlyList<SensorApp> apps, bool muted = false)
    {
        var all = apps.Aggregate(SensorUse.None, (sum, a) => sum | a.Uses);
        if (apps.Count == 0)
        {
            return !muted ? null : new IslandContent(ContentId, Texts.Get("sensor.microphoneMuted"), Texts.Get("sensor.mutedText"), MutedIcon, PanelOnly: true, Actions: Actions(all, muted))
            {
                Sensors = SensorUse.Muted,
            };
        }
        return new IslandContent(ContentId, Name(all), muted ? Texts.Get("sensor.muted") : Texts.Get("sensor.inUse"), muted ? MutedIcon : Icon(all), PanelOnly: true, Actions: Actions(all, muted),
            Rows: [.. apps.Select(a => new IslandRow(a.Id, a.Name, "", Icon: a.Icon is { } png ? new IslandIcon(Png: png) : Icon(a.Uses), Note: Name(a.Uses)))])
        {
            Sensors = muted ? all | SensorUse.Muted : all,
        };
    }

    /// <summary>Kullanmaya yeni başlayanların hapı.</summary>
    public static IslandContent Started(IReadOnlyList<SensorApp> apps, bool muted = false)
    {
        var all = apps.Aggregate(SensorUse.None, (sum, a) => sum | a.Uses);
        string what = all switch
        {
            SensorUse.Microphone => Texts.Get("sensor.usingMicrophone"),
            SensorUse.Camera => Texts.Get("sensor.usingCamera"),
            _ => Texts.Get("sensor.usingBoth"),
        };
        return new IslandContent(StartedId, string.Join(", ", apps.Select(a => a.Name)),
            what + (muted && all.HasFlag(SensorUse.Microphone) ? " · " + Texts.Get("sensor.mutedNote") : ""), Icon(all), Actions: Actions(all, muted))
        {
            Opens = new(ModuleId, ContentId),
        };
    }

    /// <summary>Kamera susturulamaz; onun için Windows'un izin sayfası açılır.</summary>
    private static IslandAction[] Actions(SensorUse uses, bool muted) =>
    [
        .. muted ? [new IslandAction(UnmuteAction, Texts.Get("sensor.unmute"))] : uses.HasFlag(SensorUse.Microphone) ? [new IslandAction(MuteAction, Texts.Get("sensor.mute"))] : Array.Empty<IslandAction>(),
        new(uses.HasFlag(SensorUse.Camera) ? CameraAccess : MicrophoneAccess, Texts.Get("sensor.access")),
    ];

    private static IslandIcon MutedIcon => new("\uF781");

    private static string Name(SensorUse uses) => uses switch
    {
        SensorUse.Microphone => Texts.Get("sensor.microphone"),
        SensorUse.Camera => Texts.Get("sensor.camera"),
        _ => Texts.Get("sensor.both"),
    };

    private static IslandIcon Icon(SensorUse uses) => new(uses.HasFlag(SensorUse.Camera) ? "\uE714" : "\uE720");
}
