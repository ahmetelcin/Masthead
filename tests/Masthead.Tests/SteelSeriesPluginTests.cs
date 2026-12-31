using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Masthead.Core.Content;
using Masthead.Core.Plugins;
using Masthead.SteelSeries;

namespace Masthead.Tests;

public class SteelSeriesPluginTests
{
    private const string StreamVolumes = """
        {"masters":{"stream":{"streaming":{"volume":0.5,"muted":false},"monitoring":{"volume":0.8,"muted":true}},"classic":{"volume":0.0,"muted":false}},"devices":{
        "game":{"stream":{"streaming":{"volume":0.3,"muted":true},"monitoring":{"volume":0.9,"muted":false}},"classic":{"volume":0.0,"muted":false}},
        "chatRender":{"stream":{"streaming":{"volume":1,"muted":false},"monitoring":{"volume":1,"muted":false}}},
        "chatCapture":{"stream":{"streaming":{"volume":1,"muted":false},"monitoring":{"volume":1,"muted":false}}},
        "media":{"stream":{"streaming":{"volume":1,"muted":false},"monitoring":{"volume":1,"muted":false}}},
        "aux":{"stream":{"streaming":{"volume":1,"muted":false},"monitoring":{"volume":1,"muted":false}}}}}
        """;

    private const string Redirections = """
        [{"streamRedirectionId":"streaming","deviceId":"","status":[{"role":"chatCapture","isEnabled":true},{"role":"game","isEnabled":false},{"role":"chatRender","isEnabled":false}]},
         {"streamRedirectionId":"monitoring","deviceId":"","status":[{"role":"game","isEnabled":true},{"role":"chatRender","isEnabled":false},{"role":"media","isEnabled":false},{"role":"chatCapture","isEnabled":false}]},
         {"streamRedirectionId":"mic","deviceId":"","status":[]}]
        """;

    private static SonarState Streaming(bool? monitoring = false, bool hasAux = false) => new(SonarMode.Streamer, [], null, [], null)
    {
        Mixes = new StreamMixes(StreamJson.Volumes(StreamVolumes, "monitoring", hasAux), StreamJson.Volumes(StreamVolumes, "streaming", hasAux), monitoring, StreamJson.Shared(Redirections)),
    };

    private static SonarConfig Config(string id, string channel, bool favorite = false, string? name = null) =>
        new(id, name ?? id, channel, favorite, null);

    private static SonarState Classic(IEnumerable<SonarConfig> configs, IEnumerable<SonarConfig>? selected = null)
    {
        var all = configs.ToArray();
        var chosen = (selected ?? []).ToArray();
        return new SonarState(SonarMode.Classic, [new("master", 1, false), new("game", 1, false)], null,
            SonarJson.Favorites(all), SonarJson.Selected(chosen))
        {
            OtherPresets = SonarJson.OtherPresets(all),
            OtherSelected = SonarJson.OtherSelected(chosen),
        };
    }

    [Fact]
    public void Reads_both_mixes()
    {
        var mixes = Streaming().Mixes!;
        Assert.Equal(["master", "game", "chatRender", "media", "chatCapture"], mixes.Personal.Select(c => c.Id));
        Assert.Equal(new SonarChannel("master", 0.8, true), mixes.Personal[0]);
        Assert.Equal(new SonarChannel("game", 0.3, true), mixes.Stream[1]);
        Assert.Contains(Streaming(hasAux: true).Mixes!.Stream, c => c.Id == "aux");
        Assert.Equal(["monitoring/game", "streaming/chatCapture"], mixes.Shared!.Where(s => s.Value).Select(s => s.Key).Order(StringComparer.Ordinal));
        Assert.Empty(StreamJson.Volumes("[]", "streaming", false));
        Assert.Null(StreamJson.Shared("{}"));
        Assert.True(StreamJson.Flag("true"));
        Assert.Null(StreamJson.Flag("\"x\""));
    }

    [Fact]
    public void Shows_one_mix_at_a_time()
    {
        var c = SonarContent.Build(Streaming(), view: new SonarView { Mix = StreamMix.Stream });
        Assert.Equal(5, ContentRules.Normalize(c)!.Sliders!.Count);
        Assert.Equal("Yayın karışımı", c.Text);
        Assert.Equal(("stream:streaming:game", 0.3, true), (c.Sliders![1].Id, c.Sliders[1].Value, c.Sliders[1].Action!.Selected));
        Assert.Null(c.Replaces);
        Assert.Null(c.Facts);
        Assert.Null(SonarContent.Build(Streaming(), view: new SonarView { Streamer = false }).Sliders);
        Assert.Null(SonarContent.BuildPresets(Streaming()));
    }

    [Fact]
    public void Mix_menu_selects_the_mix_and_monitoring()
    {
        var menu = SonarContent.BuildMixes(Streaming(monitoring: true), new SonarView())!;
        Assert.Equal(new ContentKey("sonar", SonarContent.ContentId), menu.CompanionOf);
        Assert.Equal(["mix:monitoring", "mix:streaming", "monitor", "share:game", "share:chatRender", "share:media", "share:chatCapture"], menu.Actions!.Select(a => a.Id));
        Assert.Equal([true, false, true, true, false, false, false], menu.Actions!.Select(a => a.Selected));
        Assert.Equal(3, SonarContent.BuildMixes(Streaming(), new SonarView { MixChannels = false })!.Actions!.Count);
        Assert.Equal(2, SonarContent.BuildMixes(Streaming(monitoring: null), new SonarView { MixChannels = false })!.Actions!.Count);
        Assert.True(ContentRules.Normalize(SonarContent.BuildMixes(Streaming(hasAux: true), new SonarView()))!.Actions!.Count <= ContentRules.MaxActions);
        Assert.Null(SonarContent.BuildMixes(Streaming(), new SonarView { Streamer = false }));
        Assert.Null(SonarContent.BuildMixes(Classic([]), new SonarView()));
    }

    [Fact]
    public void Builds_streamer_requests_regardless_of_culture()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
        try
        {
            var state = Streaming();
            var view = new SonarView();
            Assert.Equal("volumeSettings/streamer/streaming/game/volume/0.35", SonarContent.Request(state, "stream:streaming:game", 0.35));
            Assert.Equal("volumeSettings/streamer/monitoring/Master/volume/0.50", SonarContent.Request(state, "stream:monitoring:master", 0.5));
            Assert.Equal("volumeSettings/streamer/streaming/game/isMuted/false", SonarContent.ActionRequest("smute:streaming:game", state));
            Assert.Equal("volumeSettings/streamer/monitoring/Master/isMuted/false", SonarContent.ActionRequest("smute:monitoring:master", state));
            Assert.Equal("streamRedirections/isStreamMonitoringEnabled/true", SonarContent.ActionRequest("monitor", state));
            Assert.Equal("streamRedirections/monitoring/redirections/game/isEnabled/false", SonarContent.ActionRequest("share:game", state, view));
            Assert.Equal("streamRedirections/streaming/redirections/chatRender/isEnabled/true", SonarContent.ActionRequest("share:chatRender", state, view with { Mix = StreamMix.Stream }));
            // Klasik kipin istekleri yayıncı modunda, yayıncınınkiler klasikte hiç gönderilmez.
            Assert.Null(SonarContent.Request(state, "game", 0.5));
            Assert.Null(SonarContent.Request(state, "chatMix", 0.5));
            Assert.Null(SonarContent.ActionRequest("mute:game", state));
            Assert.Null(SonarContent.ActionRequest("eq:1", state));
            Assert.Null(SonarContent.Request(state, "stream:streaming:../mode", 0.5));
            Assert.Null(SonarContent.Request(state, "stream:baska:game", 0.5));
            var classic = Classic([]);
            Assert.Equal("volumeSettings/classic/game/Volume/0.35", SonarContent.Request(classic, "game", 0.35));
            Assert.Null(SonarContent.Request(classic, "stream:streaming:game", 0.5));
            Assert.Null(SonarContent.ActionRequest("monitor", classic));
            Assert.Null(SonarContent.ActionRequest("smute:streaming:game", classic));
            Assert.Null(SonarContent.ActionRequest("mute:game", classic with { Mode = SonarMode.Unknown }));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Predicts_the_streamer_state()
    {
        var state = SonarContent.WithSlider(Streaming(), "stream:streaming:game", 0.7);
        state = SonarContent.WithAction(state, "smute:streaming:game");
        state = SonarContent.WithAction(state, "monitor");
        state = SonarContent.WithAction(state, "share:game", new SonarView { Mix = StreamMix.Stream });
        Assert.Equal(new SonarChannel("game", 0.7, false), state.Mixes!.Stream[1]);
        Assert.Equal(0.9, state.Mixes.Personal[1].Volume);
        Assert.True(state.Mixes.Monitoring);
        Assert.True(state.Mixes.Shared!["streaming/game"]);
        Assert.False(SonarContent.IsSame(state, Streaming()));
        Assert.True(SonarContent.IsSame(Streaming(), Streaming()));
    }

    [Fact]
    public void Each_channel_has_its_own_presets()
    {
        SonarConfig[] configs =
        [
            Config("m1", "media", favorite: true),
            Config("g1", "game", favorite: true), Config("g2", "game"),
            Config("c2", "chatRender", name: "Flat"), Config("c1", "chatRender", name: "Clarity"),
        ];
        var state = Classic(configs, [Config("g2", "game"), Config("c2", "chatRender", name: "Flat"), Config("x", "chatCapture")]);
        Assert.Equal(["m1"], SonarContent.BuildPresets(state)!.Actions!.Select(a => a.Label));
        var game = SonarContent.BuildPresets(state, new SonarView { EqChannel = "game" })!;
        Assert.Equal(["g2", "g1"], game.Actions!.Select(a => a.Label));
        Assert.Equal("Oyun kanalı", game.Text);
        // Favorisi olmayan kanalda bütün ayarlar görünür.
        Assert.Equal(["Clarity", "Flat"], SonarContent.BuildPresets(state, new SonarView { EqChannel = "chatRender" })!.Actions!.Select(a => a.Label));
        Assert.Equal(["x"], SonarContent.BuildPresets(state, new SonarView { EqChannel = "chatCapture" })!.Actions!.Select(a => a.Label));
        // Kapalı kanalın yerine açık olan ilki gelir; hepsi kapalıysa sayfa yok.
        Assert.Equal("Oyun kanalı", SonarContent.BuildPresets(state, new SonarView { EqMedia = false })!.Text);
        var none = new SonarView { EqMedia = false, EqGame = false, EqChat = false, EqMic = false };
        Assert.Null(SonarContent.BuildPresets(state, none));
        Assert.Null(SonarContent.BuildEqChannels(state, none));

        var menu = SonarContent.BuildEqChannels(state, new SonarView { EqChannel = "game" })!;
        Assert.Equal(new ContentKey("sonar", SonarContent.PresetsId), menu.CompanionOf);
        Assert.Equal(["eqch:media", "eqch:game", "eqch:chatRender", "eqch:chatCapture"], menu.Actions!.Select(a => a.Id));
        Assert.Equal([false, true, false, false], menu.Actions!.Select(a => a.Selected));
        Assert.Null(SonarContent.BuildEqChannels(state, new SonarView { EqGame = false, EqChat = false, EqMic = false }));

        Assert.Equal("configs/g1/select", SonarContent.ActionRequest("eq:g1", state));
        var after = SonarContent.WithAction(state, "eq:g1");
        Assert.Equal("g1", after.OtherSelected["game"].Id);
        Assert.Null(after.SelectedPreset);
        Assert.Equal("m1", SonarContent.WithAction(state, "eq:m1").SelectedPreset!.Id);
        Assert.False(SonarContent.IsSame(state, after));
        Assert.True(SonarContent.IsSame(state, Classic(configs, [Config("g2", "game"), Config("c2", "chatRender", name: "Flat"), Config("x", "chatCapture")])));
    }

    [Fact]
    public void Long_preset_lists_are_paged()
    {
        var state = Classic(Enumerable.Range(10, 8).Select(i => Config($"c{i}", "chatRender")));
        var view = new SonarView { EqChannel = "chatRender" };
        Assert.Equal(6, SonarContent.BuildPresets(state, view)!.Actions!.Count);
        Assert.Equal(["c16", "c17"], SonarContent.BuildPresets(state, view with { EqPage = 1 })!.Actions!.Select(a => a.Label));
        Assert.Equal("c10", SonarContent.BuildPresets(state, view with { EqPage = 2 })!.Actions![0].Label);
        Assert.Contains(SonarContent.BuildEqChannels(state, view)!.Actions!, a => a.Id == "eqmore");
        // Yüzlerce ayarlı, favorisiz kanalda rastgele ayarlar dizilmez.
        Assert.Empty(SonarJson.OtherPresets(Enumerable.Range(0, 40).Select(i => Config($"g{i}", "game"))));
    }

    [Fact]
    public void Every_setting_is_read_grouped_and_translated()
    {
        string folder = Folder();
        string json = File.ReadAllText(Path.Combine(folder, "plugin.json"));
        using var doc = JsonDocument.Parse(json);
        var settings = doc.RootElement.GetProperty("settings").EnumerateArray().ToArray();
        string[] ids = [.. settings.Select(s => s.GetProperty("id").GetString()!)];
        var manifest = PluginManifest.Parse(json, "sonar");
        Assert.Equal("1.3", manifest.Version);
        // Ada en çok belli sayıda ayar okur; fazlası sessizce düşer.
        Assert.Equal(ids, manifest.Settings.Select(s => s.Id));
        string[] groups = [.. doc.RootElement.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("id").GetString()!)];
        Assert.All(settings, s =>
        {
            Assert.Contains(s.GetProperty("group").GetString(), groups);
            Assert.True(s.GetProperty("names").TryGetProperty("tr", out var _));
            Assert.Equal(s.TryGetProperty("note", out _), s.TryGetProperty("notes", out var _));
        });
        string code = string.Concat(Directory.GetFiles(folder, "*Module.cs").Select(File.ReadAllText));
        Assert.All(ids, id => Assert.Contains($"IsOn(\"{id}\")", code, StringComparison.Ordinal));
    }

    private static string Folder([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "../../src/Plugins/Masthead.SteelSeries");
}
