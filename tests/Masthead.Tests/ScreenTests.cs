using Masthead.Core.Content;
using Masthead.Core.Display;
using Masthead.Core.State;

namespace Masthead.Tests;

public class ScreenTests
{
    private static readonly ScreenInfo A = new("a", 1, 1, new(0, 0, 1920, 1080), 1, true);
    private static readonly ScreenInfo B = new("b", 2, 2, new(1920, 0, 3840, 1080), 1.25, false);
    private static readonly ScreenInfo C = new("c", 3, 3, new(-1280, 0, 0, 720), 1, false);
    private static readonly ScreenInfo[] All = [B, A, C];

    [Fact]
    public void Home_is_where_the_island_would_be_without_a_game()
    {
        string? Home(ScreenChoice c, int x = 0) => c.Home(All, (x, 10))?.Id;
        Assert.Equal("a", Home(new(ScreenMode.All)));
        Assert.Equal("a", Home(ScreenChoice.Default with { Fallback = true }));
        Assert.Equal("b", Home(new(ScreenMode.Mouse), 2000));
        Assert.Null(new ScreenChoice(ScreenMode.All).Home([], (0, 0)));
    }

    private static string Pick(ScreenChoice choice, int x = 0, string? current = null, ScreenInfo[]? screens = null, params string[] blocked) =>
        string.Concat(choice.Pick(screens ?? All, (x, 10), current, blocked.ToHashSet()).Select(s => s.Id));

    [Fact]
    public void Each_choice_picks_its_screen()
    {
        Assert.Equal("a", Pick(ScreenChoice.Default));
        Assert.Equal("b", Pick(new(ScreenMode.Mouse), x: 2000));
        Assert.Equal("c", Pick(new(ScreenMode.Mouse), x: 9999, current: "c"));
        Assert.Equal("b", Pick(new(ScreenMode.Chosen, "b")));
        Assert.Equal("abc", Pick(new(ScreenMode.All)));
        Assert.Equal("", Pick(ScreenChoice.Default, screens: []));
    }

    [Fact]
    public void Unplugged_choice_falls_back_to_the_main_screen() =>
        Assert.Equal("a", Pick(new(ScreenMode.Chosen, "b"), screens: [A, C]));

    [Fact]
    public void Mirrored_screens_get_one_island() =>
        Assert.Equal("a", Pick(new(ScreenMode.All), screens: [A, B with { Bounds = A.Bounds }]));

    [Fact]
    public void Moves_to_a_free_screen_only_when_asked()
    {
        var stay = new ScreenChoice(ScreenMode.Chosen, "b");
        var move = stay with { Fallback = true };
        Assert.Equal("b", Pick(stay, blocked: "b"));
        Assert.Equal("a", Pick(move, blocked: "b"));
        Assert.Equal("c", Pick(move, current: "c", blocked: "b"));
        Assert.Equal("c", Pick(move, blocked: ["a", "b"]));
        Assert.Equal("b", Pick(move, blocked: ["a", "b", "c"]));
        Assert.Equal("b", Pick(move, current: "a"));
        Assert.Equal("abc", Pick(new ScreenChoice(ScreenMode.All) { Fallback = true }, blocked: "a"));
    }

    [Fact]
    public void Choice_is_saved()
    {
        var choice = new ScreenChoice(ScreenMode.Chosen, @"\\?\DISPLAY#X") { Fallback = true };
        Assert.Equal(choice, IslandSettings.Parse((IslandSettings.Empty with { Screen = choice }).Serialize())!.Screen);
        Assert.Equal(ScreenChoice.Default, IslandSettings.Parse(IslandSettings.Empty.Serialize())!.Screen);
    }

    [Fact]
    public void Open_island_stays_closed_on_the_other_screens()
    {
        var state = new IslandStateMachine(new ContentOrder([]));
        state.Publish(new("a", "1"), new IslandContent("1", "Bir"));
        Assert.Null(state.Current.Elsewhere);
        state.SetHovered(true);
        Assert.Equal(IslandMode.Expanded, state.Current.Mode);
        Assert.Equal(IslandMode.Closed, state.Current.Elsewhere!.Mode);
        state.Publish(new("b", "2"), new IslandContent("2", "İki"));
        Assert.Equal(IslandMode.Split, state.Current.Elsewhere!.Mode);
        Assert.NotNull(state.Current.Elsewhere.Mini);
        state.SetHovered(false);
        Assert.Null(state.Current.Elsewhere);
    }
}
