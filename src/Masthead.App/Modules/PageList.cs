using Masthead.Core.Apps;
using Masthead.Core.Audio;
using Masthead.Core.Bluetooth;
using Masthead.Core.Calendar;
using Masthead.Core.Clipboard;
using Masthead.Core.Content;
using Masthead.Core.Controls;
using Masthead.Core.Languages;
using Masthead.Core.Notifications;
using Masthead.Core.Plugins;
using Masthead.Core.Power;
using Masthead.Core.Privacy;
using Masthead.Core.Shelf;
using Masthead.Core.Timers;
using Masthead.Core.Todos;
using Masthead.Core.Weather;

namespace Masthead.App.Modules;

/// <param name="Note">O an kendi sayfası yoksa ayarlarda adın altında yazan yer.</param>
public sealed record PageInfo(ContentKey Key, string Name, string Glyph, string? Note = null)
{
    /// <summary>Programın kendi ikonu; yoksa <see cref="Glyph"/>.</summary>
    public IslandIcon? Own { get; init; }

    public IslandIcon Icon => Own ?? new(Glyph);
}

/// <summary>Yerleşik sayfaların ve eklentilerinkinin değişmeyen adı ve simgesi, varsayılan sırayla.</summary>
public static class PageList
{
    private const string DefaultGlyph = "\uE71D";

    public static readonly ContentKey Clock = new(ClockModule.ModuleId, ClockModule.ContentId);

    public static IReadOnlyList<PageInfo> Known { get; private set; } =
    [
        new(new(MediaModule.ModuleId, MediaModule.ContentId), Texts.Get("page.music"), "\uE8D6"),
        new(Clock, Texts.Get("page.clock"), "\uE823"),
        new(new(NotificationModule.ModuleId, NoticeContent.InboxId), Texts.Get("page.notifications"), "\uEA8F"),
        new(TimerContent.Page, Texts.Get("page.timer"), "\uE916"),
        new(TodoContent.Page, Texts.Get("page.todo"), "\uE9D5"),
        new(new(VolumeModule.ModuleId, VolumeContent.ContentId), Texts.Get("page.volume"), "\uE767"),
        new(new(BatteryModule.ModuleId, BatteryContent.ContentId), Texts.Get("page.battery"), "\uE83F"),
        new(new(BluetoothModule.ModuleId, BluetoothContent.ContentId), "Bluetooth", "\uE702", Texts.Get("page.batteryNote")),
        new(PrivacyContent.Page, Texts.Get("page.sensors"), "\uE720", Texts.Get("page.sensorsNote")),
        new(CalendarContent.Page, Texts.Get("page.calendar"), "\uE787"),
        new(WeatherContent.Page, Texts.Get("page.weather"), "\uE753"),
        new(ControlsContent.Page, Texts.Get("page.controls"), "\uE9E9"),
        new(ShelfContent.Page, Texts.Get("page.shelf"), "\uE7B8", Texts.Get("page.shelfNote")),
        new(AppContent.Page, Texts.Get("page.apps"), "\uECAA", Texts.Get("page.appsNote")),
        new(ClipContent.Page, Texts.Get("page.clipboard"), "\uE77F"),
    ];

    private static readonly Dictionary<string, string> PluginNames = [];

    /// <summary>Açılışta ayarlar okunmadan önce, sonra her yeni eklentide.</summary>
    public static void Add(PluginManifest plugin)
    {
        PluginNames[plugin.Id] = plugin.Name;
        Known = [.. Known.ExceptBy(plugin.Pages.Select(p => p.Key), k => k.Key), .. plugin.Pages.Select(p => new PageInfo(p.Key, p.Name, p.Glyph ?? DefaultGlyph))];
    }

    /// <summary>Kaldırılan eklentinin sayfaları.</summary>
    public static void Remove(string moduleId) => Known = [.. Known.Where(p => p.Key.ModuleId != moduleId)];

    /// <summary>Başlığı değişen sayfalar da (ör. şarkı adı) hep aynı adla tanınır.</summary>
    public static PageInfo Describe(ContentEntry entry) => (Known.FirstOrDefault(p => p.Key == entry.Key)
        ?? (entry.Content.Layout == IslandLayout.Media ? Known[0] with { Key = entry.Key }
            : new PageInfo(entry.Key, entry.Content.Title, entry.Content.Icon?.Glyph ?? DefaultGlyph))) with { Own = entry.Content.PageIcon };

    /// <summary>Eklentinin sayfaları kendi sırasıyla: simgesine basınca ana sayfası açılsın.</summary>
    public static ContentEntry[] InOwnOrder(IReadOnlyList<ContentEntry> group)
    {
        ContentKey[] keys = [.. Known.Select(p => p.Key)];
        return [.. group.OrderBy(e => (uint)Array.IndexOf(keys, e.Key))];
    }

    /// <summary>Büyük menüde bir eklentinin tek simgesi: adı ve ikonu eklentinin, açtığı ilk sayfası.</summary>
    public static PageInfo Describe(IReadOnlyList<ContentEntry> group)
    {
        var first = Describe(group[0]);
        if (group.Count == 1)
            return first;
        return first with
        {
            Name = PluginNames.GetValueOrDefault(first.Key.ModuleId) ?? first.Name,
            Glyph = Known.FirstOrDefault(p => p.Key.ModuleId == first.Key.ModuleId)?.Glyph ?? first.Glyph,
            Own = group.Select(e => e.Content.PageIcon).FirstOrDefault(i => i is not null),
        };
    }
}
