using Masthead.Core.Content;
using Masthead.Core.Display;
using Masthead.Core.State;

namespace Masthead.Tests;

public class InputTests
{
    private static readonly PixelRect Pill = new(100, 8, 300, 40);

    [Fact]
    public void Ctrl_lets_clicks_through_until_the_mouse_leaves()
    {
        var through = new ClickThrough();
        Assert.False(through.Update(true, Pill, 150, 20, key: false, busy: false));
        Assert.True(through.Update(true, Pill, 150, 20, key: true, busy: false));
        // Tuş bırakıldı; ada küçülse de baştaki yer geçerli.
        Assert.True(through.Update(false, new(0, 0, 1, 1), 299, 39, key: false, busy: false));
        Assert.False(through.Update(false, Pill, 300, 20, key: true, busy: false));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Ctrl_does_nothing_elsewhere_or_while_typing(bool over, bool busy) =>
        Assert.False(new ClickThrough().Update(over, Pill, 150, 20, key: true, busy));

    [Theory]
    [InlineData("Ctrl + Alt + M", "Ctrl + Alt + M")]
    [InlineData("shift+win+f12", "Win + Shift + F12")]
    [InlineData("Alt + Space", "Alt + Space")]
    [InlineData("Shift + A", null)]
    [InlineData("M", null)]
    [InlineData("Ctrl + Ç", null)]
    [InlineData("2 + A", null)]
    [InlineData("", null)]
    public void Shortcuts_are_read_and_written(string text, string? expected) => Assert.Equal(expected, Shortcut.Parse(text)?.ToString());

    [Fact]
    public void Shortcut_and_animations_are_saved()
    {
        var saved = IslandSettings.Parse((IslandSettings.Empty with { Motion = MotionMode.Reduced, Shortcut = Shortcut.Parse("Ctrl+F2") }).Serialize())!;
        Assert.Equal((MotionMode.Reduced, "Ctrl + F2"), (saved.Motion, saved.Shortcut!.ToString()));
        Assert.Null(IslandSettings.Parse((IslandSettings.Empty with { Shortcut = null }).Serialize())!.Shortcut);
        var old = IslandSettings.Parse("{}")!;
        Assert.Equal((MotionMode.Windows, Shortcut.Default), (old.Motion, old.Shortcut));
        Assert.Equal(Shortcut.Default, IslandSettings.Parse("""{"shortcut":"bozuk"}""")!.Shortcut);
    }

    private static IslandStateMachine Island() => new(new ContentOrder([]), idle: new ContentKey("clock", "time"));

    [Fact]
    public void Shortcut_opens_and_closes()
    {
        var state = Island();
        state.Toggle();
        Assert.Equal(IslandMode.Expanded, state.Current.Mode);
        state.Toggle();
        Assert.Equal(IslandMode.Closed, state.Current.Mode);
        state.SetHovered(true);
        state.Toggle();
        Assert.Equal(IslandMode.Closed, state.Current.Mode);
    }

    [Fact]
    public void Opened_by_shortcut_it_closes_when_the_mouse_has_come_and_gone()
    {
        var state = Island();
        state.Toggle();
        state.SetHovered(false);
        Assert.Equal(IslandMode.Expanded, state.Current.Mode);
        state.SetHovered(true);
        state.SetHovered(false);
        Assert.Equal(IslandMode.Closed, state.Current.Mode);
        state.TogglePinned();
        state.SetHovered(true);
        state.SetHovered(false);
        Assert.Equal(IslandMode.Expanded, state.Current.Mode);
    }

    [Fact]
    public void Shortcut_shows_a_hidden_island_but_not_over_a_full_screen_app()
    {
        var state = Island();
        state.SetHidden(HideReasons.User, true);
        state.Toggle();
        Assert.Equal(IslandMode.Expanded, state.Current.Mode);
        state.SetHidden(HideReasons.Fullscreen, true);
        state.Toggle();
        state.SetHidden(HideReasons.Fullscreen, false);
        Assert.Equal(IslandMode.Closed, state.Current.Mode);
    }
}
