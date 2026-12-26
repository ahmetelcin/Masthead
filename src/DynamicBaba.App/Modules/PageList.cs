using DynamicBaba.Core.Audio;
using DynamicBaba.Core.Bluetooth;
using DynamicBaba.Core.Calendar;
using DynamicBaba.Core.Clipboard;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Controls;
using DynamicBaba.Core.Notifications;
using DynamicBaba.Core.Plugins;
using DynamicBaba.Core.Power;
using DynamicBaba.Core.Privacy;
using DynamicBaba.Core.Shelf;
using DynamicBaba.Core.Timers;
using DynamicBaba.Core.Weather;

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
        new(TimerContent.Page, "Zamanlayıcı", "\uE916"),
        new(new(VolumeModule.ModuleId, VolumeContent.ContentId), "Ses", "\uE767"),
        new(new(BatteryModule.ModuleId, BatteryContent.ContentId), "Pil", "\uE83F"),
        new(new(BluetoothModule.ModuleId, BluetoothContent.ContentId), "Bluetooth", "\uE702", "Pil sayfasında"),
        new(PrivacyContent.Page, "Mikrofon ve kamera", "\uE720", "Kullanılırken görünür"),
        new(CalendarContent.Page, "Takvim", "\uE787"),
        new(WeatherContent.Page, "Hava durumu", "\uE753"),
        new(ControlsContent.Page, "Hızlı denetimler", "\uE9E9"),
        new(ShelfContent.Page, "Dosya rafı", "\uE7B8", "Dosya bırakınca görünür"),
        new(ClipContent.Page, "Pano geçmişi", "\uE77F"),
    ];

    /// <summary>Açılışta bir kez, ayarlar okunmadan önce.</summary>
    public static void Add(IEnumerable<PluginPage> pages) =>
        Known = [.. Known, .. pages.Select(p => new PageInfo(p.Key, p.Name, p.Glyph ?? DefaultGlyph))];

    /// <summary>Başlığı değişen sayfalar da (ör. şarkı adı) hep aynı adla tanınır.</summary>
    public static PageInfo Describe(ContentEntry entry) => Known.FirstOrDefault(p => p.Key == entry.Key)
        ?? (entry.Content.Layout == IslandLayout.Media ? Known[0] with { Key = entry.Key }
            : new PageInfo(entry.Key, entry.Content.Title, entry.Content.Icon?.Glyph ?? DefaultGlyph));
}
