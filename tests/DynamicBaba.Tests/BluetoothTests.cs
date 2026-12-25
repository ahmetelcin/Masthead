using DynamicBaba.Core.Bluetooth;
using DynamicBaba.Core.Content;

namespace DynamicBaba.Tests;

public class BluetoothTests
{
    private static readonly BluetoothPeer Pad = new("p", "Xbox Wireless Controller", 50), Mouse = new("m", "Fare");

    [Fact]
    public void Lists_connected_devices()
    {
        var c = ContentRules.Normalize(BluetoothContent.Build([Pad, Mouse]))!;
        Assert.Equal([("%50", 0.5), ("Bağlı", null)], c.Rows!.Select(r => (r.Text, r.Value)));
        Assert.Null(BluetoothContent.Build([]));
    }

    [Fact]
    public void Notifies_connects_and_disconnects_only()
    {
        var notices = BluetoothContent.Notices([Mouse], [Pad]).Select(n => (n.Title, n.Text));
        Assert.Equal([("Xbox Wireless Controller", "Bağlandı · %50"), ("Fare", "Bağlantı kesildi")], notices);
        Assert.Empty(BluetoothContent.Notices([Pad], [Pad with { Battery = 49 }]));
    }
}
