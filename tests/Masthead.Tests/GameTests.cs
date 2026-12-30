using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Core.State;

namespace Masthead.Tests;

public class GameTests
{
    private static NotificationEntry Note(string module, string id = "1") => new(new(module, id), new(id, id), TimeSpan.FromSeconds(1.5));

    private static IslandStateMachine InGame(GameNotices allowed)
    {
        var m = new IslandStateMachine(new ContentOrder([]));
        m.SetGameNotices(allowed);
        m.SetHidden(HideReasons.Fullscreen, true);
        return m;
    }

    [Fact]
    public void Nothing_shows_in_a_game_unless_allowed()
    {
        var m = InGame(new());
        m.Notify(Note("volume"), transient: true);
        m.Notify(Note("notices"), dropWhenHidden: true);
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
    }

    [Fact]
    public void Allowed_volume_shows_and_the_island_hides_again()
    {
        var m = InGame(new(Volume: true));
        m.Notify(Note("volume"), transient: true);
        Assert.Equal((IslandMode.Notification, "volume"), (m.Current.Mode, m.Current.Notification!.Key.ModuleId));
        m.NotificationExpired();
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.Notify(Note("indicators", "caps"), transient: true);
        m.Notify(Note("notices"), dropWhenHidden: true);
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.Notify(Note("indicators", "brightness"), transient: true);
        Assert.Equal(IslandMode.Notification, m.Current.Mode);
    }

    [Fact]
    public void Allowed_messages_do_not_allow_volume()
    {
        var m = InGame(new(Messages: true));
        m.Notify(Note("volume"), transient: true);
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.Notify(Note("notices"), dropWhenHidden: true);
        Assert.Equal(IslandMode.Notification, m.Current.Mode);
    }

    [Fact]
    public void Waiting_notification_survives_the_volume_shown_in_a_game()
    {
        var m = InGame(new(Volume: true));
        m.Notify(Note("timer"));
        m.Notify(Note("volume"), transient: true);
        Assert.Equal("volume", m.Current.Notification!.Key.ModuleId);
        m.NotificationExpired();
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.SetHidden(HideReasons.Fullscreen, false);
        Assert.Equal((IslandMode.Notification, "timer"), (m.Current.Mode, m.Current.Notification!.Key.ModuleId));
    }

    [Fact]
    public void User_hidden_island_stays_hidden_and_mouse_does_not_open_it()
    {
        var m = InGame(new(true, true));
        m.SetHidden(HideReasons.User, true);
        m.Notify(Note("volume"), transient: true);
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.SetHovered(true);
        m.SetHidden(HideReasons.User, false);
        m.SetHidden(HideReasons.Fullscreen, false);
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
    }

    /// <summary>Ada bütün ekranlardayken yalnızca oyunun ekranındaki gizlenir; ses onda da görünmeli.</summary>
    [Fact]
    public void Screen_with_the_game_shows_only_what_is_allowed()
    {
        var m = new IslandStateMachine(new ContentOrder([]));
        Assert.Equal(IslandMode.Hidden, m.Current.InGame(new(true, true)).Mode);
        m.Notify(Note("timer"));
        m.Notify(Note("volume"), transient: true);
        var game = m.Current.InGame(new(Volume: true));
        Assert.Equal((IslandMode.Notification, "volume"), (game.Mode, game.Notification!.Key.ModuleId));
        Assert.Null(game.Under);
        Assert.Equal(IslandMode.Hidden, m.Current.InGame(new()).Mode);
    }

    [Fact]
    public void Choice_is_saved_and_off_by_default()
    {
        Assert.Equal(new GameNotices(), IslandSettings.Parse("{}")!.Game);
        foreach (var choice in new GameNotices[] { new(true), new(false, true), new(true, true) })
            Assert.Equal(choice, IslandSettings.Parse((IslandSettings.Empty with { Game = choice }).Serialize())!.Game);
    }

    [Fact]
    public void Unreachable_server_is_tried_less_and_less()
    {
        var most = TimeSpan.FromMinutes(30);
        Assert.Equal([1, 2, 4, 8, 16, 30, 30], Enumerable.Range(1, 7).Select(n => RetryRule.After(n, most).TotalMinutes));
        Assert.Equal(most, RetryRule.After(int.MaxValue, most));
    }
}
