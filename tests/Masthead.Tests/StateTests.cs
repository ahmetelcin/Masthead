using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.Tests;

public class StateTests
{
    private static readonly ContentKey Clock = new("clock", "now"), A = new("a", "1"), B = new("b", "1"), C = new("c", "1");

    private static IslandStateMachine Create(params ContentKey[] order) => new(new ContentOrder(order));
    private static void Publish(IslandStateMachine m, params ContentKey[] keys)
    {
        foreach (var k in keys) m.Publish(k, new(k.ContentId, k.ModuleId));
    }
    private static ContentKey[] Keys(IslandStateMachine m) => m.Current.Contents.Select(c => c.Key).ToArray();
    private static NotificationEntry Note(string id) => new(new("n", id), new(id, id), TimeSpan.FromSeconds(3));

    [Fact]
    public void Notice_opens_its_page_instead_of_showing_the_same_thing_twice()
    {
        var m = Create(A, B);
        Publish(m, A, B);
        var notice = Note("x");
        m.Notify(notice with { Content = notice.Content with { Opens = B } });
        Assert.Equal((IslandMode.Notification, "x"), (m.Current.Mode, m.Current.Notification?.Content.Id));
        m.SetHovered(true);
        Assert.Equal((B, false, 2), (m.Current.Page?.Key, m.Current.ShowsNotificationPage, m.Current.PageCount));
        m.ScrollPage(-1);
        Assert.Equal(A, m.Current.Page?.Key);
        m.SetHovered(false);
        Assert.Null(m.Current.Notification);

        // Üstüne gelinen küçük hap bildirimden önce gelir.
        m.Notify(notice with { Content = notice.Content with { Opens = B } });
        m.SetHovered(true, A);
        Assert.Equal(A, m.Current.Page?.Key);
        m.SetHovered(false);

        // Sayfası yoksa ya da küçük adada gizlendiyse bildirim kendi sayfasında okunur.
        m.SetChoices(m.Choices.Set(PageMenu.Small, B, false));
        m.Notify(notice with { Content = notice.Content with { Opens = B } });
        m.SetHovered(true);
        Assert.Equal((true, 2), (m.Current.ShowsNotificationPage, m.Current.PageCount));
    }

    [Fact]
    public void Page_that_only_asks_for_setup_waits_in_the_big_menu()
    {
        var m = Create(A, B);
        Publish(m, A);
        m.Publish(B, new("1", "b", PanelOnly: true) { Setup = true });
        m.SetHovered(true);
        Assert.Equal([A], Keys(m));
        m.OpenMenu();
        Assert.Equal([A, B], m.Current.Menu!.Pages.Select(p => p.Key));
        m.Publish(B, new("1", "b", PanelOnly: true));
        Assert.Equal([A, B], Keys(m));
    }

    [Fact]
    public void Slots_do_not_depend_on_publish_order()
    {
        ContentKey[][] publishOrders = [[A, B, Clock], [Clock, B, A], [B, Clock, A]];
        foreach (var keys in publishOrders)
        {
            var m = Create(Clock);
            Publish(m, keys);
            Assert.Equal([Clock, A, B], Keys(m));
        }
    }

    [Fact]
    public void Updating_or_republishing_keeps_slot()
    {
        var m = Create(Clock, A);
        Publish(m, A, Clock, A);
        Assert.Equal([Clock, A], Keys(m));
        m.Remove(Clock);
        Assert.Equal(A, m.Current.Main!.Key);
        Publish(m, Clock);
        Assert.Equal([Clock, A], Keys(m));
    }

    [Fact]
    public void Move_reorders_and_is_remembered()
    {
        var m = Create(Clock);
        Publish(m, Clock, A, B);
        m.Move(B, 0);
        Assert.Equal([B, Clock, A], Keys(m));
        m.Remove(B);
        Publish(m, B);
        Assert.Equal([B, Clock, A], Keys(m));
        m.Move(B, 99);
        Assert.Equal([Clock, A, B], Keys(m));
    }

    [Fact]
    public void Move_keeps_absent_content_in_place()
    {
        var order = new ContentOrder([Clock, A, B, C]);
        order.Move([Clock, C], C, 0);
        Assert.Equal([C, Clock, A, B], order.Known);
    }

    [Fact]
    public void Second_content_splits_and_removal_merges()
    {
        var m = Create(Clock);
        Publish(m, Clock);
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
        Publish(m, A);
        Assert.Equal(IslandMode.Split, m.Current.Mode);
        m.Remove(A);
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
    }

    [Fact]
    public void Clock_is_main_only_when_nothing_else_is_shown()
    {
        var m = new IslandStateMachine(new ContentOrder([A]), idle: Clock);
        Publish(m, Clock);
        Assert.Equal(Clock, m.Current.Main!.Key);
        Publish(m, B);
        Assert.Equal((IslandMode.Closed, B), (m.Current.Mode, m.Current.Main!.Key));
        Assert.Null(m.Current.Mini);
        Publish(m, A);
        Assert.Equal((IslandMode.Split, A, B), (m.Current.Mode, m.Current.Main!.Key, m.Current.Mini!.Key));
        Assert.Equal([A, B, Clock], Keys(m));
        m.Remove(A);
        m.Remove(B);
        Assert.Equal(Clock, m.Current.Main!.Key);
    }

    [Fact]
    public void Follows_priority()
    {
        var m = Create(Clock);
        Publish(m, Clock, A);
        m.Notify(Note("1"));
        Assert.Equal(IslandMode.Notification, m.Current.Mode);
        m.SetHovered(true);
        Assert.Equal(IslandMode.Expanded, m.Current.Mode);
        Assert.NotNull(m.Current.Notification);
        m.SetHidden(HideReasons.Fullscreen, true);
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
    }

    [Fact]
    public void Notification_while_expanded_waits()
    {
        var m = Create();
        m.SetHovered(true);
        m.Notify(Note("1"));
        m.Notify(Note("2"));
        Assert.Equal(IslandMode.Expanded, m.Current.Mode);
        Assert.Null(m.Current.Notification);
        m.SetHovered(false);
        Assert.Equal("1", m.Current.Notification!.Content.Id);
        m.NotificationExpired();
        Assert.Equal("2", m.Current.Notification!.Content.Id);
        m.NotificationExpired();
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
    }

    [Fact]
    public void Hovered_notification_counts_as_read()
    {
        var m = Create();
        m.Notify(Note("1"));
        m.SetHovered(true);
        m.SetHovered(false);
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
    }

    [Fact]
    public void Hide_reasons_are_independent()
    {
        var m = Create();
        m.SetHidden(HideReasons.User, true);
        m.SetHidden(HideReasons.Fullscreen, true);
        m.SetHidden(HideReasons.Fullscreen, false);
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.SetHidden(HideReasons.User, false);
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
    }

    [Fact]
    public void Hidden_island_keeps_only_latest_notifications()
    {
        var m = Create();
        m.SetHidden(HideReasons.Fullscreen, true);
        for (int i = 0; i < 20; i++) m.Notify(Note($"{i}"));
        m.SetHidden(HideReasons.Fullscreen, false);
        Assert.Equal("15", m.Current.Notification!.Content.Id);
    }

    [Fact]
    public void Removing_module_clears_everything_it_owns()
    {
        var m = Create();
        Publish(m, Clock, new("n", "c"));
        m.Notify(Note("1"));
        m.Notify(Note("2"));
        m.RemoveModule("n");
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
        Assert.Equal([Clock], Keys(m));
    }

    [Fact]
    public void Pinned_island_stays_open_when_mouse_leaves()
    {
        var m = Create();
        m.TogglePinned();
        Assert.Equal(IslandMode.Expanded, m.Current.Mode);
        m.SetHovered(true);
        m.SetHovered(false);
        Assert.Equal(IslandMode.Expanded, m.Current.Mode);
        m.TogglePinned();
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
    }

    [Fact]
    public void Hiding_releases_pin()
    {
        var m = Create();
        m.TogglePinned();
        m.SetHidden(HideReasons.Fullscreen, true);
        m.SetHidden(HideReasons.Fullscreen, false);
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
    }
}
