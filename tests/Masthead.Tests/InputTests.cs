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

    [Theory]
    [InlineData("Home", "Home")]
    [InlineData("Shift + F10", "Shift + F10")]
    [InlineData("Ctrl + Home", "Ctrl + Home")]
    [InlineData("M", null)]
    [InlineData("Space", null)]
    [InlineData("Up", null)]
    public void Single_keys_are_only_for_games(string text, string? expected)
    {
        Assert.Equal(expected, Shortcut.Parse(text, single: true)?.ToString());
        var saved = IslandSettings.Parse($$"""{"overlayShortcut":"{{text}}","gameShortcut":"{{text}}","shortcut":"{{text}}"}""")!;
        Assert.Equal((expected, expected), (saved.OverlayShortcut?.ToString(), saved.GameShortcut?.ToString()));
        // Adayı gizleyen kısayol her programda çalışır; tek tuş olamaz.
        Assert.Equal(text == "Ctrl + Home" ? text : Shortcut.Default.ToString(), saved.Shortcut!.ToString());
    }

    [Fact]
    public void Key_helper_takes_only_what_can_be_a_shortcut()
    {
        for (int modifiers = -1; modifiers <= 17; modifiers++)
        {
            for (int key = 0; key <= 0x100; key++)
            {
                var shortcut = new Shortcut((ShortcutModifiers)modifiers, key);
                Assert.Equal(modifiers is >= 0 and <= 15 && (shortcut.IsUsable || shortcut.IsSingle), Masthead.Keys.KeySignal.IsAllowed(modifiers, key));
            }
        }
        Assert.Equal((3, 0x24), Masthead.Keys.KeySignal.Unpack(Masthead.Keys.KeySignal.Pack(3, 0x24)));
        // Bırakma mesajı bir kısayol sayılmaz.
        Assert.False(Masthead.Keys.KeySignal.IsAllowed(0, 0));
    }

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

    [Fact]
    public void Overlay_shortcut_is_off_until_chosen()
    {
        Assert.Null(IslandSettings.Parse("{}")!.OverlayShortcut);
        Assert.Null(IslandSettings.Parse("""{"overlayShortcut":"bozuk"}""")!.OverlayShortcut);
        var saved = IslandSettings.Parse((IslandSettings.Empty with { OverlayShortcut = Shortcut.Parse("Ctrl+F10") }).Serialize())!;
        Assert.Equal(("Ctrl + F10", Shortcut.Default), (saved.OverlayShortcut!.ToString(), saved.Shortcut));
    }

    [Theory]
    [InlineData(PassKey.Ctrl, true, false, false, true)]
    [InlineData(PassKey.Ctrl, true, true, false, false)] // AltGr
    [InlineData(PassKey.Alt, false, true, false, true)]
    [InlineData(PassKey.Alt, true, true, false, false)]
    [InlineData(PassKey.Shift, false, false, true, true)]
    [InlineData(PassKey.Shift, true, false, false, false)]
    [InlineData(PassKey.Off, true, true, true, false)]
    public void Click_through_key_can_be_changed(PassKey key, bool ctrl, bool alt, bool shift, bool pressed)
    {
        Assert.Equal(pressed, key.IsPressed(ctrl, alt, shift));
        Assert.Equal(key, IslandSettings.Parse((IslandSettings.Empty with { PassKey = key }).Serialize())!.PassKey);
        Assert.Equal(PassKey.Ctrl, IslandSettings.Parse("{}")!.PassKey);
    }

    private static IslandStateMachine Island() => new(new ContentOrder([]), idle: new ContentKey("clock", "time"));

    [Fact]
    public void Shortcut_hides_the_island_and_brings_it_back()
    {
        var state = Island();
        state.SetHovered(true);
        state.ToggleHidden();
        Assert.Equal(IslandMode.Hidden, state.Current.Mode);
        state.ToggleHidden();
        Assert.Equal(IslandMode.Closed, state.Current.Mode);
        state.SetHidden(HideReasons.Fullscreen, true);
        state.ToggleHidden();
        state.ToggleHidden();
        Assert.Equal(IslandMode.Hidden, state.Current.Mode);
    }

    [Fact]
    public void A_file_dragged_with_Ctrl_does_not_catch_on_the_island_until_it_is_released()
    {
        var through = new ClickThrough();
        Assert.True(through.Update(true, Pill, 150, 20, key: true, busy: false, held: true));
        Assert.True(through.Update(false, Pill, 900, 500, key: false, busy: false, held: true));
        Assert.True(through.Update(false, Pill, 150, 20, key: false, busy: false, held: false));
        Assert.False(through.Update(false, Pill, 900, 500, key: false, busy: false, held: false));
    }
}
