using System.Collections.Concurrent;
using DynamicBaba.Core.Content;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.Notifications;
using DynamicBaba.Core.State;

namespace DynamicBaba.Tests;

public class SettingsTests
{
    private static readonly ContentKey A = new("a", "1"), B = new("b", "2");

    [Fact]
    public void Round_trips()
    {
        var read = IslandSettings.Parse(new IslandSettings([B, A], B, ["sonar"]).Serialize())!;
        Assert.Equal([B, A], read.Order);
        Assert.Equal(B, read.Page);
        Assert.Equal(["sonar"], read.DisabledModules);
        Assert.DoesNotContain("valid", new IslandSettings([B, A], B, []).Serialize(), StringComparison.Ordinal);
        Assert.Null(IslandSettings.Parse(IslandSettings.Empty.Serialize())!.Page);
    }

    [Fact]
    public void Closed_slots_round_trip_and_unknown_names_fall_back()
    {
        var closed = new ClosedLayouts(new(ClosedSlot.Cpu, ClosedSlot.Date, ClosedSlot.Empty), new(ClosedSlot.Bars, ClosedSlot.Time, ClosedSlot.Cover));
        Assert.Equal(closed, IslandSettings.Parse(new IslandSettings([], null, [], closed).Serialize())!.Closed);
        Assert.Null(IslandSettings.Parse(IslandSettings.Empty.Serialize())!.Closed);
        var read = IslandSettings.Parse("""{"closedIdle":{"left":"Yok","center":"99","right":"Cpu"}}""")!.Closed!;
        Assert.Equal(new ClosedLayout(ClosedSlot.Laptop, ClosedSlot.Time, ClosedSlot.Cpu), read.Idle);
        Assert.Equal(ClosedLayouts.Default.Music, read.Music);
    }

    [Fact]
    public void Page_choices_round_trip()
    {
        var read = IslandSettings.Parse(new IslandSettings([], null, [], Pages: new([A], [B, A])).Serialize())!.Pages!;
        Assert.Equal([A], read.HiddenInSmall);
        Assert.Equal([B, A], read.HiddenInBig);
        Assert.Empty(IslandSettings.Parse("{}")!.Pages!.HiddenInSmall);
    }

    [Fact]
    public void Notice_choices_round_trip()
    {
        var read = IslandSettings.Parse(new IslandSettings([], null, [], Notices: new([new("chat", "Discord")], HideText: true, HideBanners: false)).Serialize())!.Notices!;
        Assert.Equal([new NoticeApp("chat", "Discord")], read.Hidden);
        Assert.Equal((true, false), (read.HideText, read.HideBanners));
        var old = IslandSettings.Parse("""{"hiddenNoticeApps":[null,{"name":"x"},{"id":"a"}]}""")!.Notices!;
        Assert.Equal([new NoticeApp("a", "a")], old.Hidden);
        Assert.Equal((false, true), (old.HideText, old.HideBanners));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"order\":[{\"modu")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"order\":5}")]
    public void Broken_file_is_rejected(string json) => Assert.Null(IslandSettings.Parse(json));

    [Fact]
    public void Invalid_entries_are_skipped()
    {
        var read = IslandSettings.Parse("""{"order":[null,{"module":"a","content":"1"},{"module":"a"},{"module":"a","content":"1"}],"page":{"module":""}}""")!;
        Assert.Equal([A], read.Order);
        Assert.Null(read.Page);
        Assert.Empty(read.DisabledModules);
    }

    [Fact]
    public async Task Modules_can_be_switched_off_and_on()
    {
        var ui = new ConcurrentQueue<Action>();
        var state = new IslandStateMachine(new ContentOrder([]));
        await using var host = new ModuleHost(state, ui.Enqueue, (_, _, _) => { });
        int created = 0, changed = 0;
        ModuleChoice Choice(string id) => new(id, id, () => { created++; return new Module(id); });
        var switches = new ModuleSwitches(host, [Choice("a"), Choice("b")], ["b", "eski"]);
        switches.Changed += () => changed++;

        switches.StartEnabled();
        Assert.Equal((true, false), (switches.IsOn("a"), switches.IsOn("b")));
        switches.Set("a", false);
        switches.Set("b", true);
        switches.Set("b", true);
        switches.Set("yok", true);
        Assert.Equal((false, true), (switches.IsOn("a"), switches.IsOn("b")));
        Assert.Equal(["a", "eski"], switches.Disabled);
        Assert.Equal((2, 2), (created, changed));
        switches.Set("a", true);
        Assert.True(switches.IsOn("a"));
    }

    [Fact]
    public async Task Plugins_stay_off_until_the_user_turns_them_on()
    {
        var ui = new Queue<Action>();
        await using var host = new ModuleHost(new IslandStateMachine(new ContentOrder([])), ui.Enqueue, (_, _, _) => { });
        ModuleChoice[] choices = [new("yeni", "Yeni", () => new Module("yeni"), IsPlugin: true), new("acik", "Açık", () => new Module("acik"), IsPlugin: true)];
        var switches = new ModuleSwitches(host, choices, [], ["acik", "silinmis"]);
        switches.StartEnabled();
        Assert.Equal((false, true), (switches.IsOn("yeni"), switches.IsOn("acik")));
        switches.Set("yeni", true);
        switches.Set("acik", false);
        Assert.Equal(["silinmis", "yeni"], switches.EnabledPlugins);
        Assert.Empty(switches.Disabled);
        Assert.Equal(["yeni"], IslandSettings.Parse(new IslandSettings([], null, [], EnabledPlugins: ["yeni"]).Serialize())!.EnabledPlugins);
    }

    private sealed class Module(string id) : IIslandModule
    {
        public string Id => id;
        public Task StartAsync(IIslandContext context, CancellationToken ct) => Task.Delay(Timeout.Infinite, ct);
        public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
