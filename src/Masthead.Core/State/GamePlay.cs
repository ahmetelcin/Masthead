using Masthead.Core.Content;
using Masthead.Core.Display;
using Masthead.Core.Languages;

namespace Masthead.Core.State;

/// <summary>Bir ekranı kaplayan program veya orada oynanan oyun.</summary>
/// <param name="Process">Oyunun süreci; aynı oyun iki kez haber verilmez.</param>
/// <param name="Game">Oyunun adı; oyun olduğu bilinmiyorsa (ör. tam ekran video) <c>null</c>.</param>
/// <param name="Full">Ekranı kaplıyor; değilse pencerede oynanıyor.</param>
/// <param name="Scaled">Penceredeki oyunu başka bir program (ör. Lossless Scaling) ekrana büyütüyor.</param>
/// <param name="Window">Pencerede oynanan oyunun görüntüsünün yeri (fiziksel piksel).</param>
public sealed record ScreenApp(uint Process = 0, string? Game = null, bool Full = true, bool Scaled = false, PixelRect? Window = null)
{
    /// <summary>Oyunu büyüten programın süreci; yoksa 0.</summary>
    public uint Scaler { get; init; }
}

/// <summary>Oyun modunda adanın o ekrandaki hâli.</summary>
public enum GameIsland
{
    /// <summary>Yalnızca izin verilen bildirimlerde kısa süre görünür.</summary>
    Hidden,
    /// <summary>Kapalı ada durur; açılmaz, tıklamalar oyuna geçer.</summary>
    Slim,
    /// <summary>Oyun yokmuş gibi.</summary>
    Normal,
}

/// <summary>Hangi ekranda ne oynanıyor, oyun modu açık mı ve ada orada nasıl durmalı?</summary>
public sealed class GamePlay
{
    private readonly Dictionary<string, ScreenApp> _apps = [];
    /// <summary>Kullanıcının kendi açtığı veya kapattığı; <c>null</c> ise oyuna göre.</summary>
    private bool? _manual;
    /// <summary>Oyun yokken açılan modun ekranı.</summary>
    private string? _manualScreen;
    /// <summary>Mod bu oyun için kapatıldı; başka oyun açılınca unutulur.</summary>
    private uint _offFor;
    private uint _told;

    /// <summary>Tam ekran program veya oyun olan ekranlar.</summary>
    public IReadOnlyDictionary<string, ScreenApp> Apps => _apps;

    /// <summary>Tanınan bir oyun önde.</summary>
    public ScreenApp? Game => _apps.Values.FirstOrDefault(a => a.Game is not null);

    /// <returns>Bir şey değişti.</returns>
    public bool Set(string screen, ScreenApp? app)
    {
        if (_apps.GetValueOrDefault(screen) == app)
            return false;
        if (app is null)
            _apps.Remove(screen);
        else
            _apps[screen] = app;
        if (_manual == false && app?.Game is not null && app.Process != _offFor)
            _manual = null;
        return true;
    }

    /// <summary>Oyun modu açık.</summary>
    public bool IsOn(GameOptions options) => _manual ?? options.Auto && Game is not null;

    /// <param name="home">Oyun yoksa modun geçerli olacağı ekran.</param>
    /// <returns>Açıldı.</returns>
    public bool Toggle(GameOptions options, string? home)
    {
        bool next = !IsOn(options);
        // Kendiliğinden de öyle olacaksa kullanıcının seçimi tutulmaz, sonraki oyun yine algılanır.
        _manual = next == (options.Auto && Game is not null) ? null : next;
        (_manualScreen, _offFor) = (home, Game?.Process ?? 0);
        _told = Game?.Process ?? _told; // Bunu söyleyen zaten bu düğmedir.
        return next;
    }

    /// <summary>Acelesi olmayan işler bekleyebilir: tam ekran program var veya oyun modu açık.</summary>
    public bool IsBusy(GameOptions options) => Game is null && _apps.Count > 0 || IsOn(options);

    /// <summary>Bir ekranda tam ekran program veya oyun var; kullanıcı modu kapatmış olsa da.</summary>
    public bool IsPlaying => _apps.Count > 0 || _manual == true;

    public GameIsland Island(string screen, GameOptions options)
    {
        var app = _apps.GetValueOrDefault(screen);
        bool game = app?.Game is not null || _manual == true && Game is null && screen == _manualScreen;
        return !game ? app is null ? GameIsland.Normal : GameIsland.Hidden
            : IsOn(options) ? options.Island : GameIsland.Normal;
    }

    /// <summary>Bu oyuna geçildiği daha söylenmedi; oyuna her dönüşte yinelenmez.</summary>
    public bool Tells(ScreenApp? app, GameOptions options)
    {
        if (app?.Game is null || app.Process == _told || !IsOn(options))
            return false;
        _told = app.Process;
        return options.Announce;
    }
}

public static class GameNotice
{
    public const string ModuleId = "game";

    public static TimeSpan Time { get; } = TimeSpan.FromSeconds(2.6);

    /// <param name="game">Oyunun adı; kullanıcı modu oyun yokken açtıysa <c>null</c>.</param>
    public static NotificationEntry Build(bool on, string? game) => new(new(ModuleId, "mode"),
        new IslandContent("mode", Texts.Get(!on ? "game.turnedOff" : game is null ? "game.turnedOn" : "game.starting"), game, new("\uE7FC")), Time);
}

/// <summary>Kullanıcının kendi eklediği oyunlar ve oyun sayılmamasını istedikleri (programın tam yolu).</summary>
public sealed record GamePrograms(IReadOnlyList<string> Games, IReadOnlyList<string> Others)
{
    public static GamePrograms None { get; } = new([], []);

    /// <returns>Kullanıcı bu program için bir şey seçmediyse <c>null</c>.</returns>
    public bool? Choice(string path) => Games.Contains(path, StringComparer.OrdinalIgnoreCase) ? true
        : Others.Contains(path, StringComparer.OrdinalIgnoreCase) ? false : null;

    /// <param name="known">Seçim olmasa da oyun sayılır mıydı; öyleyse kayıt tutulmaz. Pencerenin boyuna bağlıysa <c>null</c>.</param>
    public GamePrograms Set(string path, bool game, bool? known)
    {
        string[] Without(IReadOnlyList<string> list) => [.. list.Where(p => !p.Equals(path, StringComparison.OrdinalIgnoreCase))];
        var (games, others) = (Without(Games), Without(Others));
        return game == known ? new(games, others) : game ? new([.. games, path], others) : new(games, [.. others, path]);
    }
}

/// <summary>Oyun olduğu söylenebilecek programlar; dosyaya ve Windows'a bakmadan.</summary>
public static class GameRule
{
    /// <summary>Oyunlarla aynı yerde duran ama oyun olmayanlar.</summary>
    private static readonly HashSet<string> Tools = new(StringComparer.OrdinalIgnoreCase)
    {
        "LeagueClientUx.exe", "LeagueClientUxRender.exe", "RiotClientUx.exe",
        "blender.exe", "obs64.exe", "obs32.exe", "Soundpad.exe", "wallpaper32.exe", "wallpaper64.exe", "ui32.exe", "LosslessScaling.exe",
    };

    public static bool IsTool(string path) => Tools.Contains(Path.GetFileName(path));

    /// <summary>Mağazaların oyunları kurduğu klasörler.</summary>
    private static readonly string[] Folders =
    [
        @"\steamapps\common\", @"\XboxGames\", @"\GOG Games\", @"\GOG Galaxy\Games\", @"\Ubisoft Game Launcher\games\", @"\EA Games\", @"\GameforgeClient\Games\",
    ];

    /// <summary>Bu klasörlerde oyun olmayan programlar da durur; oradaki ancak ekranı kaplıyorsa oyundur.</summary>
    public static bool IsInGameFolder(string path) => Folders.Any(f => path.Contains(f, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Oyundan başka programa geçilince büyüten programın görüntüsü kısa süre daha durur; o sırada öne gelen program büyütülen oyun sanılmasın.
    /// </summary>
    /// <param name="before">Ekranda o ana kadar görülen.</param>
    /// <param name="front">Öne gelen programın süreci.</param>
    /// <param name="known">Öne gelen de bilinen bir oyun.</param>
    public static bool IsStillScaled(ScreenApp? before, uint front, bool known) => before?.Game is not null && before.Process != front && !known;

    /// <summary>Oyunun kendi ayar ve açılış pencereleri bundan küçüktür.</summary>
    private const int SmallestWidth = 640, SmallestHeight = 400;

    public static bool IsPlayable(PixelRect window) => window.Width >= SmallestWidth && window.Height >= SmallestHeight;

    private const int MaxName = 40;

    /// <summary>Pencere adındaki sürüm ve durum atılır: "Minecraft 1.21 - Tek oyunculu" → "Minecraft 1.21".</summary>
    public static string Name(string title, string program)
    {
        string name = title.Trim();
        int dash = name.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0)
            name = name[..dash].TrimEnd();
        return name.Length == 0 ? program : name.Length > MaxName ? name[..(MaxName - 1)].TrimEnd() + "…" : name;
    }
}
