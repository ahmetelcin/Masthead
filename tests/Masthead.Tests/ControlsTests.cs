using Masthead.Core.Content;
using Masthead.Core.Controls;
using Masthead.Core.State;
using Masthead.SteelSeries;

namespace Masthead.Tests;

public class ControlsTests
{
    [Fact]
    public void Missing_hardware_has_no_button()
    {
        var content = ControlsContent.Build(new(Wifi: true, Bluetooth: null, Microphone: null));
        Assert.Equal([ControlsContent.Wifi, ControlsContent.Output, ControlsContent.Capture, ControlsContent.Lock], content.Actions!.Select(a => a.Id));
        Assert.Null(content.Sliders);
    }

    [Fact]
    public void Everything_fits_the_island_limits()
    {
        var content = ContentRules.Normalize(ControlsContent.Build(new(true, false, false, 70, ControlsContent.Wifi) { Game = true }))!;
        Assert.Equal(7, content.Actions!.Count);
        Assert.Equal(["Kapat?", "Bluetooth", "Mikrofon"], content.Actions.Take(3).Select(a => a.Label));
        Assert.Equal([true, false, false], content.Actions.Take(3).Select(a => a.Selected));
        Assert.Equal(0.7, content.Sliders![0].Value);
        Assert.Equal(SensorUse.Muted, content.Sensors);
    }

    [Theory]
    [InlineData("Kulaklıklar (2- Arctis GameBuds)", "Arctis GameBuds")]
    [InlineData("Hoparlör (Realtek(R) Audio)", "Realtek(R) Audio")]
    [InlineData("SteelSeries Sonar - Gaming (SteelSeries Sonar Virtual Audio Device)", "Sonar - Gaming")]
    [InlineData("MB169CK (2- HD Audio Driver for Display Audio)", "MB169CK")]
    [InlineData("FxSound Speakers (FxSound Audio Enhancer)", "FxSound Speakers")]
    [InlineData("Kulaklık", "Kulaklık")]
    public void Output_names_are_short(string name, string expected) => Assert.Equal(expected, ControlsContent.ShortName(name));

    [Fact]
    public void Outputs_carry_the_device_and_skip_the_microphone_path()
    {
        const string id = "{0.0.0.00000000}.{12345678-1234-1234-1234-123456789012}";
        var menu = ContentRules.Normalize(ControlsContent.Outputs([new(id, "Hoparlör", true), new("b", "SteelSeries Sonar - Microphone (SteelSeries Sonar Virtual Audio Device)", false)]))!;
        var action = Assert.Single(menu.Actions!);
        Assert.Equal((id, true), (ControlsContent.Chosen(action.Id), action.Selected));
        Assert.Null(ControlsContent.Chosen(ControlsContent.Output));
    }

    [Fact]
    public void Panel_can_be_closed_for_a_screenshot()
    {
        var m = new IslandStateMachine(new ContentOrder([]), idle: new("clock", "now"));
        m.Publish(new("clock", "now"), new("now", "14:32"));
        m.TogglePinned();
        m.OpenMenu();
        Assert.Equal(IslandMode.Expanded, m.Current.Mode);
        m.Close();
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
    }

    private static readonly SonarState Sonar = new(SonarMode.Classic,
        [new("master", 1, false), new("game", 1, false), new("chatRender", 1, false), new("media", 1, false), new("chatCapture", 1, false)], null, [], null)
    {
        Devices = SonarJson.Outputs("""
            [{"id":"{0}.{ear}","friendlyName":"Kulaklık (2- Arctis GameBuds)","dataFlow":"render","state":"active","isVad":false},
             {"id":"spk","friendlyName":"Hoparlör (Realtek(R) Audio)","dataFlow":"render","state":"active","isVad":false},
             {"id":"vad","friendlyName":"SteelSeries Sonar - Gaming","dataFlow":"render","state":"active","isVad":true},
             {"id":"mic","friendlyName":"Mikrofon","dataFlow":"capture","state":"active","isVad":false}]
            """),
        Routes = new Dictionary<string, string> { ["game"] = "spk", ["chat"] = "spk", ["media"] = "spk", ["aux"] = "spk", ["mic"] = "mic" },
    };

    [Fact]
    public void Sonar_moves_all_channels_or_one_but_never_the_microphone()
    {
        Assert.Equal(["{0}.{ear}", "spk"], Sonar.Devices.Select(d => d.Id));
        Assert.Equal(["game", "chat", "media"], SonarContent.RouteRequests(Sonar, null, "{0}.{ear}").Select(p => p.Split('/')[1]));
        Assert.Equal(["classicRedirections/chat/deviceId/%7B0%7D.%7Bear%7D"], SonarContent.RouteRequests(Sonar, "chat", "{0}.{ear}"));
        Assert.Empty(SonarContent.RouteRequests(Sonar, null, "spk"));
        Assert.Empty(SonarContent.RouteRequests(Sonar, null, "vad"));

        var split = SonarContent.WithRoute(Sonar, "chat", "{0}.{ear}");
        Assert.False(SonarContent.IsSame(Sonar, split));
        Assert.DoesNotContain(SonarContent.BuildOutputs(split, null)!.Actions!, a => a.Selected);
        Assert.Equal("Arctis GameBuds", SonarContent.BuildOutputs(split, "chat")!.Actions!.Single(a => a.Selected).Label);
        Assert.Null(SonarContent.BuildOutputs(Sonar with { Routes = new Dictionary<string, string>() }, null));
    }

    [Fact]
    public void Channel_button_goes_around()
    {
        var seen = new List<string?>();
        string? route = null;
        for (int i = 0; i < 4; i++)
            seen.Add(route = SonarContent.NextRoute(Sonar, route));
        Assert.Equal(["game", "chat", "media", null], seen);
    }

    [Fact]
    public void Sonar_outputs_wait_until_the_menu_is_opened()
    {
        var m = new IslandStateMachine(new ContentOrder([]), idle: ControlsContent.Page);
        m.Publish(ControlsContent.Page, ControlsContent.Build(new()));
        m.Publish(new("sonar", SonarContent.OutputsId), SonarContent.BuildOutputs(Sonar, null)!);
        m.TogglePinned();
        Assert.Null(m.Current.Companion);
        m.Publish(ControlsContent.OutputsPage, ControlsContent.Outputs([new("a", "Hoparlör", true)]));
        Assert.Equal("Sonar çıkışı", m.Current.Companion!.Content.Title);
        m.Remove(new("sonar", SonarContent.OutputsId));
        Assert.Equal("Ses çıkışı", m.Current.Companion!.Content.Title);
        m.Remove(ControlsContent.OutputsPage);
        Assert.Null(m.Current.Companion);
    }
}
