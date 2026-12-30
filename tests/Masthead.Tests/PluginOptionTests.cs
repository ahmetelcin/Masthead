using Masthead.Core.Content;
using Masthead.Core.Display;
using Masthead.Core.Plugins;
using Masthead.Core.State;

namespace Masthead.Tests;

public class PluginOptionTests
{
    private const string Json = """
        {"id":"a","name":"A","api":1,"file":"a.dll",
         "groups":[{"id":"skor","name":"Score","names":{"en":"Score!"},"glyph":"X"},{"id":"skor"},{"id":"../x"},null],
         "overlays":[{"id":"tablo","name":"Table","group":"skor"},{"id":"tablo"},{"id":"öteki"},{"id":"b","group":"yok"}],
         "settings":[
           {"id":"ses"},{"id":"kapali","default":false,"group":"skor"},{"id":"tuhaf","default":"false","group":"yok"},
           {"id":"renk","type":"choice","default":"mavi","options":[{"id":"kirmizi","name":"Red"},{"id":"mavi"},{"id":"mavi"},null]},
           {"id":"ilk","type":"choice","default":true,"options":[{"id":"bir"},{"id":"iki"}]},
           {"id":"bos","type":"choice","options":[]},{"id":"gelecek","type":"slider"}]}
        """;

    [Fact]
    public void Manifest_reads_groups_defaults_choices_and_overlays()
    {
        var m = PluginManifest.Parse(Json, "a");
        Assert.Equal(["skor"], m.Groups.Select(g => g.Id));
        Assert.Equal([new("tablo", "Table", "skor"), new PluginOverlay("b", "b", null)], m.Overlays);
        Assert.Equal(["ses", "kapali", "tuhaf", "renk", "ilk"], m.Settings.Select(s => s.Id));
        Assert.Equal([true, false, true], m.Settings.Take(3).Select(s => s.On));
        Assert.Equal([null, "skor", null], m.Settings.Take(3).Select(s => s.Group));
        Assert.Equal((new PluginOption("kirmizi", "Red"), 2, "mavi"), (m.Settings[3].Options![0], m.Settings[3].Options!.Count, m.Settings[3].Default));
        Assert.Equal("bir", m.Settings[4].Default);
    }

    [Fact]
    public void Forty_settings_fit()
    {
        string many = string.Join(',', Enumerable.Range(0, 50).Select(i => $$"""{"id":"s{{i}}"}"""));
        Assert.Equal(40, PluginManifest.Parse($$"""{"id":"a","api":1,"file":"a.dll","settings":[{{many}}]}""", "a").Settings.Count);
    }

    [Fact]
    public void Choices_survive_saving_and_forgetting()
    {
        var manifest = PluginManifest.Parse(Json, "a");
        var options = new PluginOptions();
        options.Learn(manifest);
        Assert.Equal((true, false, "mavi", null), (options.IsOn("a", "ses"), options.IsOn("a", "kapali"), options.Choice("a", "renk"), options.Choice("a", "ses")));
        var place = new OverlayPlace(OverlayScreen.Chosen, OverlayPosition.Bottom, "ekran");
        options.Set("a", "kapali", true);
        options.Set("a", "ses", false);
        options.Choose("a", "renk", "kirmizi");
        options.Choose("a", "renk", "yok");
        options.Move("a", "tablo", place);

        var read = IslandSettings.Parse((IslandSettings.Empty with
        {
            PluginOptionsOff = options.Off, PluginOptionsOn = options.On, PluginChoices = options.Choices, OverlayPlaces = options.Places,
        }).Serialize())!;
        options = new(read.PluginOptionsOff, read.PluginOptionsOn, read.PluginChoices, read.OverlayPlaces);
        options.Learn(manifest);
        Assert.Equal((false, true, "kirmizi", place), (options.IsOn("a", "ses"), options.IsOn("a", "kapali"), options.Choice("a", "renk"), options.Place("a", "tablo")));

        // Varsayılana dönen seçim kayıtta yer tutmaz.
        options.Set("a", "kapali", false);
        options.Set("a", "ses", true);
        options.Choose("a", "renk", "mavi");
        options.Move("a", "tablo", new());
        Assert.Equal((0, 0, 0, 0), (options.Off.Count, options.On.Count, options.Choices.Count, options.Places.Count));

        options.Set("a", "ses", false);
        options.Move("a", "tablo", place);
        options.Forget("a");
        Assert.Equal((0, 0), (options.Off.Count, options.Places.Count));
    }

    [Fact]
    public void Removed_option_falls_back_to_the_default()
    {
        var options = new PluginOptions(choices: new Dictionary<string, string> { ["a/renk"] = "silinmis" });
        options.Learn(PluginManifest.Parse(Json, "a"));
        Assert.Equal("mavi", options.Choice("a", "renk"));
    }

    private static ScreenInfo Screen(string id, int left, bool primary = false) => new(id, 1, 0, new(left, 0, left + 1000, 600), 1, primary);

    [Fact]
    public void Overlay_finds_its_screen()
    {
        ScreenInfo a = Screen("a", 0, primary: true), b = Screen("b", 1000);
        ScreenInfo[] both = [a, b];
        HashSet<string> none = [], onA = ["a"], onB = ["b"];
        Assert.Equal("a", new OverlayPlace().Pick(both, none, "a")!.Id);
        Assert.Equal("b", new OverlayPlace().Pick(both, onB, "a")!.Id);
        Assert.Equal("b", new OverlayPlace(OverlayScreen.Other).Pick(both, onA, "a")!.Id);
        Assert.Equal("a", new OverlayPlace(OverlayScreen.Other).Pick(both, onB, "a")!.Id);
        Assert.Equal("a", new OverlayPlace(OverlayScreen.Other).Pick([a], onA, "a")!.Id);
        Assert.Equal("b", new OverlayPlace(OverlayScreen.Chosen, Id: "b").Pick(both, onA, "a")!.Id);
        Assert.Equal("a", new OverlayPlace(OverlayScreen.Chosen, Id: "yok").Pick(both, onA, "a")!.Id);
        Assert.Null(new OverlayPlace().Pick([], none, null));
    }

    [Theory]
    [InlineData(OverlayPosition.TopLeft, 110, 10)]
    [InlineData(OverlayPosition.Top, 550, 50)]
    [InlineData(OverlayPosition.Right, 990, 235)]
    [InlineData(OverlayPosition.BottomRight, 990, 460)]
    public void Overlays_in_the_same_place_are_stacked(OverlayPosition position, int x, int y)
    {
        var placed = OverlayPlace.Stack(new(100, 0, 1100, 600), position, [(100, 50), (100, 70)], margin: 10, gap: 10, top: 40);
        Assert.Equal([new(x, y, x + 100, y + 50), new PixelRect(x, y + 60, x + 100, y + 130)], placed);
    }

    [Fact]
    public void Badges_and_long_text_are_kept_within_limits()
    {
        var c = ContentRules.Normalize(new("a", "x") { LongText = "bir\r\niki " + new string('a', 5000), Badge = new("X") })!;
        Assert.StartsWith("bir\niki", c.LongText, StringComparison.Ordinal);
        Assert.Equal(ContentRules.MaxLongText, c.LongText!.Length);
        Assert.Null(ContentRules.Normalize(new IslandContent("a", "x") { Badge = new("çok uzun"), LongText = "  " })!.LongText);

        var state = new IslandStateMachine(new ContentOrder([]));
        state.Publish(new(new("m", "a"), c with { PanelOnly = true }, 0));
        state.Publish(new(new("m", "b"), new("b", "y"), 0));
        Assert.Equal([new ContentKey("m", "a")], state.Current.Badges.Select(b => b.Key));
        state.SetHovered(true, new("m", "a"));
        Assert.Equal("a", state.Current.Page!.Key.ContentId);
        state.Remove(new("m", "a"));
        Assert.Empty(state.Current.Badges);
    }

    [Fact]
    public void An_activity_in_the_bubble_leaves_the_closed_island_alone()
    {
        IslandContent download = new("progress", "Oyun", "%42", new("X"), 0.42);
        var state = new IslandStateMachine(new ContentOrder([]), idle: new("clock", "clock"));
        state.Publish(new(new("clock", "clock"), new("clock", "10:00"), 0));
        state.Publish(new(new("steam", "progress"), ContentRules.Normalize(download)!, 0));
        Assert.Equal("steam", state.Current.Main!.Key.ModuleId);

        state.Publish(new(new("steam", "progress"), ContentRules.Normalize(download.InBubble())!, 0));
        Assert.Equal((IslandMode.Closed, "clock"), (state.Current.Mode, state.Current.Main!.Key.ModuleId));
        Assert.Equal(new IslandBadge(new("steam", "progress"), new("X"), 0.42), Assert.Single(state.Current.Badges));
        Assert.Equal(1, ContentRules.Normalize(download with { BadgeProgress = 7 })!.BadgeProgress);
        Assert.Null(ContentRules.Normalize(download with { BadgeProgress = double.NaN })!.BadgeProgress);
    }

    [Fact]
    public void Plugin_hears_about_its_own_settings_but_not_about_overlay_places()
    {
        var options = new PluginOptions();
        List<string> heard = [];
        bool seen = true;
        options.PluginChanged += id =>
        {
            heard.Add(id);
            seen = options.IsOn(id, "x"); // Yeni değer haber verilmeden önce yerindedir.
        };
        options.Set("a", "x", false);
        options.Set("a", "x", false);
        options.Move("b", "table", new OverlayPlace(OverlayScreen.Other));
        Assert.Equal(["a"], heard);
        Assert.False(seen);
    }

    /// <summary>Aradaki sarmalayıcının iletmediği çağrı eklentiye hiç ulaşmaz ve kimse fark etmez.</summary>
    [Fact]
    public void Every_call_reaches_the_plugin_behind_the_wrapper()
    {
        var wrapper = typeof(PluginLoader).GetNestedType("PluginModule", System.Reflection.BindingFlags.NonPublic)!;
        var map = wrapper.GetInterfaceMap(typeof(Masthead.Core.Modules.IIslandModule));
        Assert.All(map.TargetMethods, m => Assert.Equal(wrapper, m.DeclaringType));
    }
}
