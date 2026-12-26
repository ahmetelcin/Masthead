using System.Globalization;
using System.IO;
using System.Diagnostics;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Audio;
using DynamicBaba.Core.Bluetooth;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Media;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.Privacy;

namespace DynamicBaba.App.Modules;

/// <summary>Tray'deki test menüsünün ve <c>--test</c> kipinin içerik kaynağı.</summary>
/// <param name="initial">Başlarken yayınlanacaklar: split, song, lyrics, countdown, mixer, fakeapps.</param>
public sealed class TestModule(IReadOnlyCollection<string> initial) : IIslandModule
{
    public const string ModuleId = "test";
    private const string ActivityId = "activity", SongId = "song", CountdownId = "countdown", MixerId = "mixer", PresetsId = "eq";
    private const string StopAction = "stop", PlayAction = MediaContent.ToggleAction, MutePrefix = "mute:";

    private static readonly BluetoothPeer[] FakeDevices =
        [new("pad", "Xbox Wireless Controller", 50), new("mouse", "Fare", 85), new("phone", "Telefon")];

    // Gerçek uygulamalar isteği hemen uygulamaz; gecikme, eski değerlerin geri gelmesini taklit eder.
    private static readonly TimeSpan Lag = TimeSpan.FromMilliseconds(300);

    private readonly Lock _gate = new();
    private volatile IIslandContext? _context;
    private readonly HashSet<string> _muted = [];
    private int _count;
    private IslandTimeline _song = new(TimeSpan.FromSeconds(214), TimeSpan.FromSeconds(42), CanSeek: true);
    private long _songAt = Stopwatch.GetTimestamp();
    private string _preset = "flat";
    private IslandSlider[] _channels =
    [
        new("game", "Oyun", 0.8), new("chat", "Sohbet", 0.6), new("media", "Medya", 0.4),
        new("aux", "Aux", 0.5), new("chatmix", "ChatMix", 0.5),
    ];

    private static readonly Lyrics FakeLyrics = Lyrics.Parse(string.Join('\n', Enumerable.Range(0, 60).Select(i =>
        string.Create(CultureInfo.InvariantCulture, $"[{i * 4 / 60}:{i * 4 % 60}]{(i % 7) switch { 3 => "", 5 => "Bu satır, ikinci menüde iki satıra taşacak kadar uzun yazılmış sahte bir söz", var n => $"Sahte sözün {i}. satırı{new string('.', n)}" }}"))))!;

    private const string SourcePrefix = "source:";
    private static readonly string[] FakeApps =
    [
        "Spotify", "MSEdge", "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "com.squirrel.Discord.Discord", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App",
        "Microsoft.Windows.Photos_8wekyb3d8bbwe!App", "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App", "olmayan.exe",
    ];
    /// <summary>"cover=dosya.png": şarkının kapağı.</summary>
    private readonly IslandIcon _cover = initial.FirstOrDefault(i => i.StartsWith("cover=", StringComparison.Ordinal)) is { } file
        ? new(Png: File.ReadAllBytes(file["cover=".Length..])) : new("\uE8D6");
    private string _source = SourcePrefix + "0";
    private (string Name, byte[]? Icon)[]? _fakeApps;

    public string Id => ModuleId;

    public Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        if (initial.Contains("split"))
            Split();
        if (initial.Contains("song"))
            PlaySong();
        if (initial.Contains("fakeapps"))
        {
            AppVolume App(string name, double level, bool muted = false) => new(name, name, level, muted, true);
            context.Publish(AppVolumeContent.Build([App("Spotify", 0.8), App("Zen", 1), App("Discord", 0.35), App("Oyun", 0.6, muted: true), App("Uzun adlı bir uygulama", 0.5)])!
                with { CompanionOf = new(ModuleId, MixerId) });
        }
        if (initial.Contains("countdown"))
            StartCountdown();
        // Kamera açılmadan yeşil noktayı denemek için.
        if (initial.Contains("fakecamera"))
            context.Publish(PrivacyContent.Build([new("test", "Kamera denemesi", SensorUse.Camera), new("call", "Sahte görüşme", SensorUse.Camera | SensorUse.Microphone)])!);
        if (initial.Contains("mixer"))
            ShowMixer();
        // "devices=3": pil sayfasına katılan sahte Bluetooth aygıtları.
        if (initial.FirstOrDefault(i => i.StartsWith("devices=", StringComparison.Ordinal)) is { } devices
            && int.TryParse(devices["devices=".Length..], CultureInfo.InvariantCulture, out int count))
        {
            context.Publish(BluetoothContent.Build([.. FakeDevices.Take(count)])!);
        }
        return Task.CompletedTask;
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        switch (contentId, actionId)
        {
            case (_, StopAction):
                _context?.Remove(contentId);
                break;
            case (SongId, _) when actionId.StartsWith(SourcePrefix, StringComparison.Ordinal):
                _source = actionId;
                PlaySong();
                break;
            case (SongId, PlayAction):
                lock (_gate)
                    MoveSong(_song.PositionAt(Stopwatch.GetElapsedTime(_songAt)), _song.Rate > 0 ? 0 : 1);
                PlaySong();
                break;
            case (MixerId, _) when actionId.StartsWith(MutePrefix, StringComparison.Ordinal):
                lock (_gate)
                {
                    if (!_muted.Remove(actionId))
                        _muted.Add(actionId);
                }
                ShowMixer();
                break;
            case (PresetsId, _):
                _preset = actionId;
                ShowMixer();
                break;
        }
        return Task.CompletedTask;
    }

    public async Task OnSliderAsync(string contentId, string sliderId, double value, CancellationToken ct)
    {
        await Task.Delay(Lag, ct);
        lock (_gate)
            _channels = _channels.Select(c => c.Id == sliderId ? c with { Value = value } : c).ToArray();
        ShowMixer();
        _context?.Log(string.Create(CultureInfo.InvariantCulture, $"{sliderId} = {value:F2}"));
    }

    public async Task OnSeekAsync(string contentId, TimeSpan position, CancellationToken ct)
    {
        PlaySong(); // Eski konum bir kez daha gelir.
        await Task.Delay(Lag, ct);
        lock (_gate)
            MoveSong(position + Lag, _song.Rate);
        PlaySong();
        _context?.Log($"Sarıldı: {position}");
    }

    public void SendNotification()
    {
        int n = Interlocked.Increment(ref _count);
        _context?.Notify(new IslandContent($"n{n}", $"Test bildirimi {n}", n % 2 == 1 ? "Bu sahte bir bildirim."
            : "Bu da uzun bir sahte bildirim: iki satıra sığan kısmı görünür, daha fazlası üç nokta ile kesilir.", new IslandIcon("\uEA8F")));
    }

    /// <summary>Ses tuşuna basılmış gibi kısa gösterge.</summary>
    public void SendLevel(double level) => _context?.Notify(VolumeContent.Notice(
        new VolumeState("Hoparlör", 0, false), new VolumeState("Hoparlör", level, false))!,
        TimeSpan.FromSeconds(1.5), transient: true);

    public void Split() => _context?.Publish(new IslandContent(ActivityId, "Test etkinliği", "Küçük hapta duran içerik",
        new IslandIcon("\uE916"), 0.65, [new IslandAction(StopAction, "Bitir", new IslandIcon("\uE71A"))]));

    public void PlaySong()
    {
        IslandTimeline now;
        lock (_gate)
        {
            MoveSong(_song.PositionAt(Stopwatch.GetElapsedTime(_songAt)), _song.Rate);
            now = _song;
        }
        var play = now.Rate > 0
            ? new IslandAction(PlayAction, "Duraklat", new IslandIcon("\uE769"))
            : new IslandAction(PlayAction, "Devam et", new IslandIcon("\uE768"));
        _context?.Publish(new IslandContent(SongId, "Test şarkısı", "Sahte sanatçı", _cover,
            Actions: [play, new IslandAction(StopAction, "Bitir", new IslandIcon("\uE71A"))], Timeline: now,
            Layout: IslandLayout.Media, Playing: now.Rate > 0, Lyrics: initial.Contains("lyrics") ? FakeLyrics : null, Sources: FakeSources()));
    }

    /// <summary>"sources=5": Başlat menüsündeki ilk beş uygulama, ses kaynağıymış gibi.</summary>
    private IslandSource[]? FakeSources()
    {
        if (initial.FirstOrDefault(i => i.StartsWith("sources=", StringComparison.Ordinal)) is not { } option
            || !int.TryParse(option["sources=".Length..], CultureInfo.InvariantCulture, out int count))
            return null;
        _fakeApps ??= [.. FakeApps.Take(count).Select(ShellApp.Describe)];
        return [.. _fakeApps.Select((a, i) => new IslandSource($"{SourcePrefix}{i}", a.Name, a.Icon is null ? null : new IslandIcon(Png: a.Icon),
            $"{SourcePrefix}{i}" == _source, Playing: i % 3 == 0))];
    }

    public void StartCountdown() => _context?.Publish(new IslandContent(CountdownId, "Geri sayım",
        Icon: new IslandIcon("\uE916"), Actions: [new IslandAction(StopAction, "Bitir")],
        Timeline: new IslandTimeline(TimeSpan.FromSeconds(90), TimeSpan.Zero, Countdown: true)));

    public void ShowMixer()
    {
        IslandSlider[] channels;
        lock (_gate)
        {
            channels = _channels.Select(c => c with
            {
                Action = new IslandAction(MutePrefix + c.Id, $"{c.Label} sustur",
                    new IslandIcon(_muted.Contains(MutePrefix + c.Id) ? "\uE74F" : "\uE767"), _muted.Contains(MutePrefix + c.Id)),
            }).ToArray();
        }
        IslandAction Preset(string id, string label) => new(id, label, Selected: id == _preset);
        _context?.Publish(new IslandContent(MixerId, "Ses kanalları", Icon: new IslandIcon("\uE767"), Sliders: channels,
            PanelOnly: true));
        _context?.Publish(new IslandContent(PresetsId, "EQ", "Müzik kanalı", new IslandIcon("\uE9D9"), PanelOnly: true, Layout: IslandLayout.Choices,
            Actions: [Preset("flat", "Düz"), Preset("fps", "FPS"), Preset("music", "Müzik"), Preset("bass", "Bas"), Preset("voice", "Konuşma")]));
    }

    public void Merge()
    {
        foreach (string id in new[] { ActivityId, SongId, CountdownId, MixerId, PresetsId })
            _context?.Remove(id);
    }

    public ValueTask DisposeAsync()
    {
        _context = null;
        return ValueTask.CompletedTask;
    }

    private void MoveSong(TimeSpan position, double rate)
    {
        _song = _song with { Position = position, Rate = rate };
        _songAt = Stopwatch.GetTimestamp();
    }
}
