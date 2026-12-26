using DynamicBaba.Core.Content;

namespace DynamicBaba.Core.Privacy;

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
            return !muted ? null : new IslandContent(ContentId, "Mikrofon susturuldu", "Hiçbir program ses alamaz.", MutedIcon, PanelOnly: true, Actions: Actions(all, muted))
            {
                Sensors = SensorUse.Muted,
            };
        }
        return new IslandContent(ContentId, Name(all), muted ? "susturuldu" : "kullanılıyor", muted ? MutedIcon : Icon(all), PanelOnly: true, Actions: Actions(all, muted),
            Rows: [.. apps.Select(a => new IslandRow(a.Id, a.Name, Name(a.Uses), Icon: a.Icon is { } png ? new IslandIcon(Png: png) : Icon(a.Uses)))])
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
            SensorUse.Microphone => "Mikrofonu",
            SensorUse.Camera => "Kamerayı",
            _ => "Mikrofonu ve kamerayı",
        };
        return new IslandContent(StartedId, string.Join(", ", apps.Select(a => a.Name)),
            $"{what} kullanıyor" + (muted && all.HasFlag(SensorUse.Microphone) ? " · susturulmuş" : ""), Icon(all), Actions: Actions(all, muted));
    }

    /// <summary>Kamera susturulamaz; onun için Windows'un izin sayfası açılır.</summary>
    private static IslandAction[] Actions(SensorUse uses, bool muted) =>
    [
        .. muted ? [new IslandAction(UnmuteAction, "Mikrofonu aç")] : uses.HasFlag(SensorUse.Microphone) ? [new IslandAction(MuteAction, "Sustur")] : Array.Empty<IslandAction>(),
        new(uses.HasFlag(SensorUse.Camera) ? CameraAccess : MicrophoneAccess, "İzinler"),
    ];

    private static IslandIcon MutedIcon => new("\uF781");

    private static string Name(SensorUse uses) => uses switch
    {
        SensorUse.Microphone => "Mikrofon",
        SensorUse.Camera => "Kamera",
        _ => "Mikrofon ve kamera",
    };

    private static IslandIcon Icon(SensorUse uses) => new(uses.HasFlag(SensorUse.Camera) ? "\uE714" : "\uE720");
}
