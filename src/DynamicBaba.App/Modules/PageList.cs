using DynamicBaba.Core.Asus;
using DynamicBaba.Core.Audio;
using DynamicBaba.Core.Bluetooth;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Notifications;
using DynamicBaba.Core.Plugins;
using DynamicBaba.Core.Power;
using DynamicBaba.Core.Sonar;

namespace DynamicBaba.App.Modules;

/// <param name="Note">O an kendi sayfası yoksa ayarlarda adın altında yazan yer.</param>
public sealed record PageInfo(ContentKey Key, string Name, string Glyph, string? Note = null);

/// <summary>Yerleşik sayfaların ve eklentilerinkinin değişmeyen adı ve simgesi, varsayılan sırayla.</summary>
public static class PageList
{
    private const string DefaultGlyph = "\uE71D";

    public static readonly ContentKey Clock = new(ClockModule.ModuleId, ClockModule.ContentId);

    public static IReadOnlyList<PageInfo> Known { get; private set; } =
    [
        new(new(MediaModule.ModuleId, MediaModule.ContentId), "Müzik", "\uE8D6"),
        new(Clock, "Saat", "\uE823"),
        new(new(NotificationModule.ModuleId, NoticeContent.InboxId), "Bildirimler", "\uEA8F"),
        new(new(SonarModule.ModuleId, SonarContent.ContentId), "Sonar", "\uE9E9"),
        new(new(SonarModule.ModuleId, SonarContent.PresetsId), "Sonar EQ", "\uE9D9"),
        new(new(VolumeModule.ModuleId, VolumeContent.ContentId), "Ses", "\uE767", "Sonar sayfasında"),
        new(new(BatteryModule.ModuleId, BatteryContent.ContentId), "Pil", "\uE83F"),
        new(new(GHelperModule.ModuleId, AsusContent.ContentId), "G-Helper", "\uE945"),
        new(new(BluetoothModule.ModuleId, BluetoothContent.ContentId), "Bluetooth", "\uE702", "Pil sayfasında"),
    ];

    /// <summary>Açılışta bir kez, ayarlar okunmadan önce.</summary>
    public static void Add(IEnumerable<PluginPage> pages) =>
        Known = [.. Known, .. pages.Select(p => new PageInfo(p.Key, p.Name, p.Glyph ?? DefaultGlyph))];

    /// <summary>Başlığı değişen sayfalar da (ör. şarkı adı) hep aynı adla tanınır.</summary>
    public static PageInfo Describe(ContentEntry entry) => Known.FirstOrDefault(p => p.Key == entry.Key)
        ?? (entry.Content.Layout == IslandLayout.Media ? Known[0] with { Key = entry.Key }
            : new PageInfo(entry.Key, entry.Content.Title, entry.Content.Icon?.Glyph ?? DefaultGlyph));
}
