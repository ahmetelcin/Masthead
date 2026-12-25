using System.Globalization;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Power;

namespace DynamicBaba.Core.Bluetooth;

/// <param name="Id">Aygıtın bütün parçalarında ortak kimlik; aynı kulaklık iki kez görünmesin.</param>
/// <param name="Battery">Yüzde; aygıt bildirmiyorsa <c>null</c>.</param>
public sealed record BluetoothPeer(string Id, string Name, int? Battery = null);

public static class BluetoothContent
{
    public const string ContentId = "devices";

    /// <returns>Bağlı aygıt yoksa <c>null</c>.</returns>
    public static IslandContent? Build(IReadOnlyCollection<BluetoothPeer> peers) => peers.Count == 0 ? null
        : new IslandContent(ContentId, "Bluetooth", $"{peers.Count} aygıt bağlı", Icon, PanelOnly: true,
            Rows: [.. peers.Select(p => new IslandRow(p.Id, p.Name, p.Battery is { } b ? Percent(b) : "Bağlı", p.Battery / 100.0, Icon))],
            JoinTo: BatteryContent.Page);

    /// <summary>İki durum arasında bağlanan ve kopan aygıtların bildirimleri.</summary>
    public static IEnumerable<IslandContent> Notices(IReadOnlyCollection<BluetoothPeer> before, IReadOnlyCollection<BluetoothPeer> now)
    {
        foreach (var peer in now.ExceptBy(before.Select(p => p.Id), p => p.Id))
            yield return Notice(peer, peer.Battery is { } b ? $"Bağlandı · {Percent(b)}" : "Bağlandı");
        foreach (var peer in before.ExceptBy(now.Select(p => p.Id), p => p.Id))
            yield return Notice(peer, "Bağlantı kesildi");
    }

    private static IslandContent Notice(BluetoothPeer peer, string text) => new(peer.Id, peer.Name, text, Icon);

    private static IslandIcon Icon => new("\uE702");

    private static string Percent(int value) => string.Create(CultureInfo.InvariantCulture, $"%{value}");
}
