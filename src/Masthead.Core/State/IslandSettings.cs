using System.Text.Json;
using System.Text.Json.Serialization;
using Masthead.Core.Apps;
using Masthead.Core.Clipboard;
using Masthead.Core.Content;
using Masthead.Core.Display;
using Masthead.Core.Notifications;
using Masthead.Core.Updates;

namespace Masthead.Core.State;

/// <summary>Diske kaydedilen kullanıcı tercihleri.</summary>
/// <param name="Order">Sayfa sırası; o an yayında olmayan içerikler de yerini korur.</param>
/// <param name="Page">Panelde son açık kalan sayfa.</param>
/// <param name="Closed">Kapalı adanın bölümleri; hiç kaydedilmediyse <c>null</c>.</param>
/// <param name="DisabledModules">Kullanıcının kapattıkları. Kapalılar yazılır ki sonradan eklenen modüller açık gelsin.</param>
/// <param name="EnabledPlugins">Kullanıcının açtığı eklentiler ve kapalı başlayan modüller; yeni gelen kapalı başlar.</param>
public sealed record IslandSettings(
    IReadOnlyList<ContentKey> Order,
    ContentKey? Page,
    IReadOnlyList<string> DisabledModules,
    ClosedLayouts? Closed = null,
    LyricsSettings? Lyrics = null,
    NoticeSettings? Notices = null,
    PageChoices? Pages = null,
    IReadOnlyList<string>? EnabledPlugins = null)
{
    /// <summary>Dilin kodu; <c>null</c> ise Windows'unki.</summary>
    public string? Language { get; init; }

    public ScreenChoice Screen { get; init; } = ScreenChoice.Default;

    public ClipSettings Clips { get; init; } = ClipSettings.Default;

    /// <summary>Onaylanan eklentilerin dosya özetleri; hiç kaydedilmemişse <c>null</c>.</summary>
    public IReadOnlyDictionary<string, string>? PluginHashes { get; init; }

    /// <summary>Eklentilerin kapatılan ayarları.</summary>
    public IReadOnlyList<string> PluginOptionsOff { get; init; } = [];

    /// <summary>Eklentilerin kapalı başlayıp açılan ayarları.</summary>
    public IReadOnlyList<string> PluginOptionsOn { get; init; } = [];

    /// <summary>Eklentilerin seçenekli ayarlarında varsayılandan farklı seçilenler.</summary>
    public IReadOnlyDictionary<string, string> PluginChoices { get; init; } = new Dictionary<string, string>();

    /// <summary>Eklentilerin katmanlarının yerleri.</summary>
    public IReadOnlyDictionary<string, OverlayPlace> OverlayPlaces { get; init; } = new Dictionary<string, OverlayPlace>();

    public HomeScreens Homes { get; init; } = HomeScreens.Default;

    /// <summary>Kullanıcının seçtiği uygulamalar, sırasıyla.</summary>
    public IReadOnlyList<AppPin> Apps { get; init; } = [];

    public MotionMode Motion { get; init; }

    public PassKey PassKey { get; init; }

    public IslandLook Look { get; init; } = new();

    public UpdateMode Updates { get; init; }

    /// <summary>Yeni sürüm haber verilir ve menüde görünür.</summary>
    public bool UpdateAlerts { get; init; } = true;

    public GameOptions Game { get; init; } = new();

    public GamePrograms GamePrograms { get; init; } = GamePrograms.None;

    /// <summary>Oyun modunu açıp kapatan kısayol; <c>null</c> ise kapalı.</summary>
    public Shortcut? GameShortcut { get; init; }

    public QualityOptions Quality { get; init; } = new();

    /// <summary>İlk açılış ekranı bitirilmedi. Eski dosyalarda yoktur: onların kurulumu bitmiş sayılır.</summary>
    public bool SetupPending { get; init; }

    /// <summary>Adayı gizleyip gösteren kısayol; <c>null</c> ise kapalı.</summary>
    public Shortcut? Shortcut { get; init; } = Shortcut.Default;

    /// <summary>Oyun üstü tabloları gizleyip gösteren kısayol; <c>null</c> ise kapalı.</summary>
    public Shortcut? OverlayShortcut { get; init; }

    public static IslandSettings Empty { get; } = new([], null, []);

    /// <summary>Dosya biçimi; alanlar eksik olabilir.</summary>
    private sealed record Saved(Key?[]? Order, Key? Page, string?[]? DisabledModules, Slots? ClosedIdle = null, Slots? ClosedMusic = null,
        string? LyricsMode = null, string? LyricsPlace = null,
        App?[]? HiddenNoticeApps = null, bool HideNoticeText = false,
        Key?[]? HiddenInSmall = null, Key?[]? HiddenInBig = null, string?[]? EnabledPlugins = null,
        bool ShowWindowsBanners = false, string? NoticeTone = null, string? NoticeVolume = null, string? Language = null, string? Motion = null, string? Shortcut = null,
        string? ScreenMode = null, string? ScreenId = null, bool ScreenFallback = false,
        bool KeepClipSecrets = false, string? ClipKeep = null, Dictionary<string, string?>? PluginHashes = null,
        bool ShowClipSuspects = false, bool ClearClipsOnLock = false, string?[]? ClipPrograms = null, string? Updates = null, bool SetupPending = false,
        string?[]? PluginOptionsOff = null, string? PassKey = null, bool HideUpdateAlerts = false,
        string? Theme = null, bool KeepThemeColor = false, string? Opacity = null, string? Corners = null, bool VolumeInGames = false, bool NoticesInGames = false,
        bool BrightnessInGames = false, bool NoticesOnlyInGame = false, bool BusyInGames = false, int MaxFps = 0, bool NoBlur = false, bool NoShadow = false,
        string?[]? PluginOptionsOn = null, Dictionary<string, string?>? PluginChoices = null, Dictionary<string, Place?>? OverlayPlaces = null,
        string? FollowSpeed = null, HomeSaved?[]? Homes = null, Key?[]? SharedCards = null, PinSaved?[]? Apps = null, string? OverlayShortcut = null,
        bool NoGameMode = false, string? IslandInGames = null, bool NoGameNotice = false, string?[]? Games = null, string?[]? NotGames = null, string? GameShortcut = null, int MaxFpsInGames = 0);

    private sealed record HomeSaved(string? Id, string? Name, string? Glyph, TileSaved?[]? Tiles);

    private sealed record TileSaved(string? Module, string? Content, int Width, int Height);

    private sealed record PinSaved(string? Name, string? Target);

    private sealed record Place(string? Screen, string? Position, string? ScreenId);

    /// <summary>Adanın sesi yerine Windows'unki.</summary>
    private const string WindowsTone = "windows";

    private sealed record App(string? Id, string? Name);

    /// <summary>Asıl seçimler; yedekleri tanımayan sürümler de okuyabilsin diye ayrı durur.</summary>
    private sealed record Slots(string? Left, string? Center, string? Right, More? LeftMore = null, More? CenterMore = null, More? RightMore = null)
    {
        public static Slots? From(ClosedLayout? layout) => layout is null ? null
            : new(layout.Left.First.ToString(), layout.Center.First.ToString(), layout.Right.First.ToString(), More.From(layout.Left), More.From(layout.Center), More.From(layout.Right));

        /// <summary>Tanınmayan bölüm varsayılana döner.</summary>
        public ClosedLayout Read(ClosedLayout fallback) => new(Read(Left, LeftMore, fallback.Left), Read(Center, CenterMore, fallback.Center), Read(Right, RightMore, fallback.Right));

        private static SlotChoice Read(string? first, More? more, SlotChoice fallback) => ReadName(first, fallback.First) is var slot && slot == ClosedSlot.Empty ? slot
            : new SlotChoice([slot, .. (more?.Slots ?? []).Select(s => ReadName(s, ClosedSlot.Empty))], more?.Together ?? 1);
    }

    private sealed record More(string?[]? Slots, int Together)
    {
        public static More? From(SlotChoice choice) => choice.Slots.Count < 2 ? null : new([.. choice.More.Select(s => s.ToString())], choice.Together);
    }

    private static T ReadName<T>(string? name, T fallback) where T : struct, Enum =>
        Enum.TryParse<T>(name, out var value) && Enum.IsDefined(value) ? value : fallback;

    private sealed record Key(string? Module, string? Content)
    {
        [JsonIgnore]
        public ContentKey? Valid => string.IsNullOrEmpty(Module) || string.IsNullOrEmpty(Content) ? null : new(Module, Content);
    }

    private static readonly JsonSerializerOptions Format = new(JsonSerializerOptions.Web) { WriteIndented = true };

    public string Serialize() => JsonSerializer.Serialize(new Saved(
        [.. Order.Select(k => new Key(k.ModuleId, k.ContentId))],
        Page is { } p ? new Key(p.ModuleId, p.ContentId) : null,
        [.. DisabledModules], Slots.From(Closed?.Idle), Slots.From(Closed?.Music),
        Lyrics?.Mode.ToString(), Lyrics?.Place.ToString(),
        Notices is null ? null : [.. Notices.Hidden.Select(a => new App(a.Id, a.Name))], Notices?.HideText ?? false,
        Keys(Pages?.HiddenInSmall), Keys(Pages?.HiddenInBig), [.. EnabledPlugins ?? []],
        ShowWindowsBanners: Notices is { HideBanners: false },
        NoticeTone: Notices is null ? null : Notices.Tone ?? WindowsTone, NoticeVolume: Notices?.Volume.ToString(), Language: Language,
        Motion: Motion.ToString(), Shortcut: Shortcut?.ToString() ?? "",
        ScreenMode: Screen.Mode.ToString(), ScreenId: Screen.Id, ScreenFallback: Screen.Fallback,
        KeepClipSecrets: !Clips.SkipSecrets, ClipKeep: Clips.Keep.ToString(), PluginHashes: PluginHashes?.ToDictionary(p => p.Key, p => (string?)p.Value),
        ShowClipSuspects: !Clips.MaskSuspects, ClearClipsOnLock: Clips.ClearOnLock,
        ClipPrograms: Clips.Programs == ClipSource.DefaultPrograms ? null : [.. Clips.Programs], Updates: Updates.ToString(), SetupPending: SetupPending, PluginOptionsOff: [.. PluginOptionsOff], PassKey: PassKey.ToString(), HideUpdateAlerts: !UpdateAlerts,
        Theme: Look.Theme, KeepThemeColor: !Look.SongColor, Opacity: Look.Opacity.ToString(), Corners: Look.Corners.ToString(), VolumeInGames: Game.Volume, NoticesInGames: Game.Messages,
        BrightnessInGames: Game.Brightness, NoticesOnlyInGame: Game.OnlyThere, BusyInGames: !Game.Quiet,
        MaxFps: Quality.Fps, NoBlur: !Quality.Blur, NoShadow: !Quality.Shadow,
        PluginOptionsOn: [.. PluginOptionsOn], PluginChoices: PluginChoices.ToDictionary(c => c.Key, c => (string?)c.Value),
        OverlayPlaces: OverlayPlaces.ToDictionary(p => p.Key, p => (Place?)new Place(p.Value.Screen.ToString(), p.Value.Position.ToString(), p.Value.Id)),
        FollowSpeed: Screen.Speed.ToString(),
        Homes: Homes.Layouts.Count == 0 ? null : [.. Homes.Layouts.Select(l => new HomeSaved(l.Id, l.Name, l.Glyph, [.. l.Tiles.Select(t => new TileSaved(t.Page.ModuleId, t.Page.ContentId, t.Width, t.Height))]))],
        SharedCards: Homes.Shared.Count == 0 ? null : Keys(Homes.Shared),
        Apps: Apps.Count == 0 ? null : [.. Apps.Select(a => new PinSaved(a.Name, a.Target))], OverlayShortcut: OverlayShortcut?.ToString(),
        NoGameMode: !Game.Auto, IslandInGames: Game.Island.ToString(), NoGameNotice: !Game.Announce,
        Games: GamePrograms.Games.Count == 0 ? null : [.. GamePrograms.Games], NotGames: GamePrograms.Others.Count == 0 ? null : [.. GamePrograms.Others], GameShortcut: GameShortcut?.ToString(), MaxFpsInGames: Game.MaxFps), Format);

    private static HomeScreens ReadHomes(HomeSaved?[]? homes, Key?[]? shared) => new(
        [.. (homes ?? []).Where(h => !string.IsNullOrEmpty(h?.Id)).DistinctBy(h => h!.Id).Select(h => new HomeLayout(h!.Id!, h.Name, h.Glyph is { Length: 1 } ? h.Glyph : HomeLayout.DefaultGlyph,
            [.. (h.Tiles ?? []).Where(t => !string.IsNullOrEmpty(t?.Module) && !string.IsNullOrEmpty(t.Content))
                .Select(t => HomeLayout.Clamp(new(new(t!.Module!, t.Content!), t.Width, t.Height))).DistinctBy(t => t.Page)]))], Read(shared));

    private static Key?[]? Keys(IReadOnlyList<ContentKey>? keys) => keys is null ? null : [.. keys.Select(k => new Key(k.ModuleId, k.ContentId))];

    private static ContentKey[] Read(Key?[]? keys) => [.. (keys ?? []).Select(k => k?.Valid).OfType<ContentKey>().Distinct()];

    private static string[] Ids(string?[]? ids) => [.. (ids ?? []).OfType<string>().Distinct(StringComparer.Ordinal)];

    /// <returns>Dosya bozuksa <c>null</c>; geçersiz tek tek kayıtlar atlanır.</returns>
    public static IslandSettings? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Saved>(json, Format) is { } saved
                ? new IslandSettings(
                    Read(saved.Order),
                    saved.Page?.Valid,
                    Ids(saved.DisabledModules),
                    saved.ClosedIdle is null && saved.ClosedMusic is null ? null : new ClosedLayouts(
                        saved.ClosedIdle?.Read(ClosedLayouts.Default.Idle) ?? ClosedLayouts.Default.Idle,
                        saved.ClosedMusic?.Read(ClosedLayouts.Default.Music) ?? ClosedLayouts.Default.Music),
                    saved.LyricsMode is null && saved.LyricsPlace is null ? null : new LyricsSettings(
                        ReadName(saved.LyricsMode, LyricsSettings.Default.Mode), ReadName(saved.LyricsPlace, LyricsSettings.Default.Place)),
                    new NoticeSettings([.. (saved.HiddenNoticeApps ?? []).Where(a => !string.IsNullOrEmpty(a?.Id))
                        .Select(a => new NoticeApp(a!.Id!, a.Name ?? a.Id!)).DistinctBy(a => a.Id)], saved.HideNoticeText, !saved.ShowWindowsBanners,
                        saved.NoticeTone == WindowsTone ? null : Notifications.NoticeTone.All.FirstOrDefault(t => t.Id == saved.NoticeTone)?.Id ?? NoticeSettings.DefaultTone,
                        ReadName(saved.NoticeVolume, NoticeSettings.Default.Volume)),
                    new PageChoices(Read(saved.HiddenInSmall), Read(saved.HiddenInBig)), Ids(saved.EnabledPlugins)) 
                    {
                        Language = saved.Language,
                        Screen = new ScreenChoice(ReadName(saved.ScreenMode, Display.ScreenMode.Primary), saved.ScreenId)
                        {
                            Fallback = saved.ScreenFallback,
                            Speed = ReadName(saved.FollowSpeed, Display.FollowSpeed.Fast),
                        },
                        Clips = new ClipSettings(!saved.KeepClipSecrets, ReadName(saved.ClipKeep, ClipSettings.Default.Keep))
                        {
                            MaskSuspects = !saved.ShowClipSuspects,
                            ClearOnLock = saved.ClearClipsOnLock,
                            Programs = saved.ClipPrograms is null ? ClipSource.DefaultPrograms : Ids(saved.ClipPrograms),
                        },
                        PluginHashes = saved.PluginHashes?.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value!),
                        SetupPending = saved.SetupPending,
                        Game = new GameOptions(saved.VolumeInGames, saved.NoticesInGames, saved.BrightnessInGames)
                        {
                            OnlyThere = saved.NoticesOnlyInGame,
                            Quiet = !saved.BusyInGames,
                            Auto = !saved.NoGameMode,
                            Island = ReadName(saved.IslandInGames, GameIsland.Hidden),
                            Announce = !saved.NoGameNotice,
                            MaxFps = QualityOptions.GameRates.Contains(saved.MaxFpsInGames) ? saved.MaxFpsInGames : 0,
                        },
                        GamePrograms = new GamePrograms(Ids(saved.Games), Ids(saved.NotGames)),
                        GameShortcut = saved.GameShortcut is { } gameKeys ? Shortcut.Parse(gameKeys, single: true) : null,
                        Quality = new QualityOptions(QualityOptions.Rates.Contains(saved.MaxFps) ? saved.MaxFps : 0, !saved.NoBlur, !saved.NoShadow),
                        Homes = ReadHomes(saved.Homes, saved.SharedCards),
                        Apps = [.. (saved.Apps ?? []).Where(a => AppPin.IsValid(a?.Target) && !string.IsNullOrWhiteSpace(a!.Name)).Select(a => new AppPin(a!.Name!, a.Target!)).DistinctBy(a => a.Target, StringComparer.OrdinalIgnoreCase).Take(AppContent.Max)],
                        PluginOptionsOff = Ids(saved.PluginOptionsOff),
                        PluginOptionsOn = Ids(saved.PluginOptionsOn),
                        PluginChoices = (saved.PluginChoices ?? []).Where(c => c.Value is not null).ToDictionary(c => c.Key, c => c.Value!),
                        OverlayPlaces = (saved.OverlayPlaces ?? []).Where(p => p.Value is not null).ToDictionary(p => p.Key, p =>
                            new OverlayPlace(ReadName(p.Value!.Screen, OverlayScreen.Game), ReadName(p.Value.Position, OverlayPosition.TopLeft), p.Value.ScreenId)),
                        Updates = ReadName(saved.Updates, UpdateMode.Ask),
                        Look = new IslandLook(ThemeColors.All.FirstOrDefault(t => t.Id == saved.Theme)?.Id ?? ThemeColors.DefaultId)
                        {
                            SongColor = !saved.KeepThemeColor,
                            Opacity = ReadName(saved.Opacity, IslandOpacity.Solid),
                            Corners = ReadName(saved.Corners, IslandCorners.Round),
                        },
                        UpdateAlerts = !saved.HideUpdateAlerts,
                        PassKey = ReadName(saved.PassKey, State.PassKey.Ctrl),
                        Motion = ReadName(saved.Motion, MotionMode.Windows),
                        Shortcut = saved.Shortcut is "" ? null : saved.Shortcut is { } keys ? Shortcut.Parse(keys) ?? Shortcut.Default : Shortcut.Default,
                        OverlayShortcut = saved.OverlayShortcut is { } overlayKeys ? Shortcut.Parse(overlayKeys, single: true) : null,
                    }
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
