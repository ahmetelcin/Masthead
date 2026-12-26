using System.Globalization;
using System.Text.Json;
using DynamicBaba.Core.Content;
using DynamicBaba.SteelSeries;

namespace DynamicBaba.Tests;

public class SonarContentTests
{
    private const string Volumes = """
        {"masters":{"stream":{},"classic":{"volume":1.0,"muted":false}},"devices":{
        "game":{"stream":{},"classic":{"volume":0.98,"muted":false}},"chatRender":{"stream":{},"classic":{"volume":0.5,"muted":true}},
        "chatCapture":{"stream":{},"classic":{"volume":1.0,"muted":false}},"media":{"stream":{},"classic":{"volume":0.7,"muted":false}},
        "aux":{"stream":{},"classic":{"volume":0.45,"muted":false}},"yeni":{"classic":{"volume":1}}}}
        """;

    private static readonly SonarPreset Pop = new("1", "Music: Pop"), Flat = new("2", "Flat");

    private static SonarState State(SonarMode mode = SonarMode.Classic, double? chatMix = 0, SonarPreset? selected = null, params SonarPreset[] presets) =>
        new(mode, SonarJson.ClassicVolumes(Volumes), chatMix, presets, selected);

    [Fact]
    public void Shows_channels_microphone_and_chat_mix()
    {
        var c = SonarContent.Build(State());
        Assert.Equal(["Oyun", "Sohbet", "Medya", "Aux", "Mikrofon", "ChatMix"], c.Sliders!.Select(s => s.Label));
        Assert.Equal([0.98, 0.5, 0.7, 0.45, 1, 0.5], c.Sliders!.Select(s => s.Value));
        Assert.Equal([false, true, false, false, false], c.Sliders!.Take(5).Select(s => s.Action!.Selected));
        Assert.Null(c.Sliders![5].Action);
        Assert.True(c.PanelOnly);
        Assert.Equal(6, ContentRules.Normalize(c)!.Sliders!.Count);
    }

    [Fact]
    public void Unused_aux_is_hidden_and_master_comes_first()
    {
        Assert.True(SonarJson.HasAux("""[{"role":"media","isVad":true},{"role":"aux","isVad":true}]"""));
        Assert.False(SonarJson.HasAux("""[{"role":"media","isVad":true},{"role":"none","isVad":false}]"""));
        Assert.False(SonarJson.HasAux("{}"));
        Assert.Equal(["master", "game", "chatRender", "media", "chatCapture"], SonarJson.Visible(Volumes, hasAux: false).Select(c => c.Id));
        Assert.Contains(SonarJson.Visible(Volumes, hasAux: true), c => c.Id == "aux");
        Assert.Equal("volumeSettings/classic/master/Volume/0.50", SonarContent.SliderRequest("master", 0.5));
    }

    [Fact]
    public void Notifies_the_changed_channel_but_not_the_master()
    {
        SonarChannel[] before = [new("master", 1, false), new("game", 0.5, false), new("media", 0.7, false)];
        Assert.Null(SonarContent.Notice(before, [before[0] with { Volume = 0.5 }, before[1], before[2]]));
        Assert.True(SonarContent.MasterChanged(before, [before[0] with { Volume = 0.5 }, before[1], before[2]]));
        Assert.False(SonarContent.MasterChanged(before, [before[0], before[1] with { Volume = 0.1 }, before[2]]));
        Assert.Null(SonarContent.Notice(before, [before[0], before[1] with { Volume = 0.501 }, before[2]]));
        var level = SonarContent.Notice(before, [before[0], before[1], before[2] with { Volume = 0.65 }])!;
        Assert.Equal(("Medya", "%65", 0.65), (level.Text, level.Title, level.Progress));
        var muted = SonarContent.Notice(before, [before[0], before[1] with { Muted = true }, before[2]])!;
        Assert.Equal((level.Id, "Oyun", "Sessiz", 0), (muted.Id, muted.Text, muted.Title, muted.Progress));
    }

    [Fact]
    public void Streamer_mode_shows_only_a_note()
    {
        var c = SonarContent.Build(State(SonarMode.Streamer));
        Assert.Equal(SonarContent.StreamerNote, c.Text);
        Assert.Null(c.Sliders);
        Assert.Null(SonarContent.BuildPresets(State(SonarMode.Streamer, presets: [Pop])));
        Assert.Null(SonarContent.BuildPresets(State()));
    }

    [Theory]
    [InlineData("\"classic\"", SonarMode.Classic)]
    [InlineData("\"stream\"", SonarMode.Streamer)]
    [InlineData("\"baska\"", SonarMode.Unknown)]
    public void Reads_mode(string json, SonarMode expected) => Assert.Equal(expected, SonarJson.Mode(json));

    [Theory]
    [InlineData("""{"balance":-0.5,"state":"enabled"}""", -0.5)]
    [InlineData("""{"balance":0.0,"state":"differentDeviceSelected"}""", null)]
    [InlineData("{}", null)]
    public void Chat_mix_needs_a_supporting_device(string json, double? expected) => Assert.Equal(expected, SonarJson.ChatMix(json));

    [Fact]
    public void Reads_only_media_presets_in_favorite_order()
    {
        var configs = JsonSerializer.Deserialize<SonarConfig[]>("""
            [{"id":"g","name":"Oyun","virtualAudioDevice":"game","isFavorite":true,"favoritePosition":0},
             {"id":"2","name":"Flat","virtualAudioDevice":"media","isFavorite":true,"favoritePosition":5},
             {"id":"1","name":"Music: Pop","virtualAudioDevice":"media","isFavorite":true,"favoritePosition":0},
             {"id":"3","name":"Diğer","virtualAudioDevice":"media","isFavorite":false,"favoritePosition":null,"data":{"x":1}}]
            """, JsonSerializerOptions.Web)!;
        Assert.Equal([Pop, Flat], SonarJson.Favorites(configs));
        Assert.Equal(Flat, SonarJson.Selected(configs));
    }

    [Fact]
    public void Selected_preset_is_visible_even_if_not_favorite()
    {
        var c = SonarContent.BuildPresets(State(selected: new("9", "Özel"), presets: [Pop, Flat]))!;
        Assert.Equal(["Özel", "Pop", "Flat"], c.Actions!.Select(a => a.Label));
        Assert.Equal([true, false, false], c.Actions!.Select(a => a.Selected));
        var full = Enumerable.Range(0, 6).Select(i => new SonarPreset($"p{i}", $"P{i}")).ToArray();
        Assert.Equal(SonarContent.MaxPresets, SonarContent.BuildPresets(State(selected: new("9", "Özel"), presets: full))!.Actions!.Count);
    }

    [Fact]
    public void Builds_requests_regardless_of_culture()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
        try
        {
            Assert.Equal("volumeSettings/classic/media/Volume/0.35", SonarContent.SliderRequest("media", 0.35));
            Assert.Equal("v1/chatMix?balance=-0.50", SonarContent.SliderRequest("chatMix", 0.25));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
        Assert.Null(SonarContent.SliderRequest("../mode/stream", 1));
        Assert.Equal("volumeSettings/classic/chatRender/Mute/false", SonarContent.ActionRequest("mute:chatRender", State()));
        Assert.Equal("volumeSettings/classic/game/Mute/true", SonarContent.ActionRequest("mute:game", State()));
        Assert.Equal("configs/a%2Fb/select", SonarContent.ActionRequest("eq:a/b", State()));
        Assert.Null(SonarContent.ActionRequest("mute:yok", State()));
    }

    [Fact]
    public void Accepts_only_local_addresses()
    {
        Assert.Equal("https://127.0.0.1:6327/", SonarJson.GgAddress("""{"ggEncryptedAddress":"127.0.0.1:6327"}""")!.ToString());
        Assert.Null(SonarJson.GgAddress("""{"ggEncryptedAddress":"192.168.1.5:6327"}"""));
        Assert.Null(SonarJson.GgAddress("""{"ggEncryptedAddress":"127.0.0.1@evil.com"}"""));
        Assert.Null(SonarJson.GgAddress("{}"));
        static string Sub(string running, string address) =>
            """{"subApps":{"sonar":{"isRunning":RUN,"metadata":{"webServerAddress":"ADR"}}}}""".Replace("RUN", running, StringComparison.Ordinal).Replace("ADR", address, StringComparison.Ordinal);
        Assert.Equal(5555, SonarJson.SonarAddress(Sub("true", "http://127.0.0.1:5555"))!.Port);
        Assert.Null(SonarJson.SonarAddress(Sub("false", "http://127.0.0.1:5555")));
        Assert.Null(SonarJson.SonarAddress(Sub("true", "http://example.com:5555")));
        Assert.Null(SonarJson.SonarAddress(Sub("true", "")));
    }

    [Fact]
    public void Predicts_state_after_a_request()
    {
        var state = SonarContent.WithSlider(SonarContent.WithSlider(State(presets: [Pop, Flat]), "game", 0.2), "chatMix", 0.25);
        state = SonarContent.WithAction(SonarContent.WithAction(state, "mute:game"), "eq:2");
        Assert.Equal((0.2, true), (state.Channels[0].Volume, state.Channels[0].Muted));
        Assert.Equal((-0.5, Flat), (state.ChatMix, state.SelectedPreset));
    }

    [Fact]
    public void Compares_states_by_value()
    {
        Assert.True(SonarContent.IsSame(State(presets: [Pop]), State(presets: [Pop])));
        Assert.False(SonarContent.IsSame(State(selected: Pop), State(selected: Flat)));
        Assert.False(SonarContent.IsSame(State(), null));
    }
}
