using Masthead.Core.Content;
using Masthead.Core.State;

namespace Masthead.Tests;

public class PageTests
{
    [Fact]
    public void Joined_content_adds_its_rows_instead_of_a_page()
    {
        ContentKey list = new("battery", "battery"), extra = new("bluetooth", "devices"), clock = new("clock", "now");
        var m = new IslandStateMachine(new ContentOrder([]), idle: clock);
        m.Publish(extra, new("devices", "Bluetooth", PanelOnly: true, Rows: [new("m", "Fare", "Bağlı")], JoinTo: list));
        Assert.Equal([extra], m.Current.Contents.Select(c => c.Key));
        m.Publish(list, new("battery", "Cihazlar", PanelOnly: true, Rows: [new("l", "Laptop", "%80")], Facts: [new(ClosedSlot.Laptop, "%80")]));
        m.Publish(clock, new("now", "14:32", Layout: IslandLayout.Summary, Facts: [new(ClosedSlot.Time, "14:32")]));
        Assert.Equal([clock, list], m.Current.Contents.Select(c => c.Key).OrderByDescending(k => k.ModuleId));
        Assert.Equal(["Laptop", "Fare"], m.Current.Contents.Single(c => c.Key == list).Content.Rows!.Select(r => r.Label));
        Assert.Equal(["%80"], m.Current.Contents.Single(c => c.Key == clock).Content.Rows!.Select(r => r.Text));
    }

    private static readonly ContentKey Clock = new("clock", "now"), Song = new("song", "1"), Sonar = new("sonar", "mix");
    private readonly IslandStateMachine _m = new(new ContentOrder([]), idle: Clock);

    public PageTests()
    {
        _m.Publish(Sonar, new("mix", "Sonar", PanelOnly: true));
        _m.Publish(Clock, new("now", "12:00"));
        _m.Publish(Song, new("1", "Şarkı"));
    }

    private ContentKey Page => _m.Current.Page!.Key;

    [Fact]
    public void Big_menu_opens_from_the_panel_and_closes_with_the_island()
    {
        _m.OpenMenu();
        Assert.Null(_m.Current.Menu); // Kapalı adada ev simgesi yok.
        _m.SetHovered(true);
        _m.OpenMenu();
        Assert.Null(_m.Current.Menu!.Page);
        var page = Page;
        _m.ScrollPage(1);
        Assert.Equal(page, Page);
        _m.OpenMenu(Sonar);
        Assert.Equal(Sonar, _m.Current.Menu!.Page!.Key);
        _m.Remove(Sonar);
        Assert.Null(_m.Current.Menu!.Page); // Program kapanınca ana sayfaya döner.
        _m.SetHovered(false);
        _m.SetHovered(true);
        Assert.Null(_m.Current.Menu);
    }

    [Fact]
    public void Big_menu_announces_the_update()
    {
        var offer = new Masthead.Core.Updates.UpdateOffer(new(1, 1, 0), "", false);
        _m.SetUpdate(offer);
        _m.SetHovered(true);
        _m.OpenMenu();
        Assert.Equal(offer, _m.Current.Menu!.Update);
        _m.SetUpdate(null);
        Assert.Null(_m.Current.Menu!.Update);
    }

    [Fact]
    public void Each_menu_shows_only_its_ticked_pages()
    {
        int changes = 0;
        _m.PagesChanged += () => changes++;
        _m.SetChoices(_m.Choices.Set(PageMenu.Small, Song, false).Set(PageMenu.Big, Sonar, false).Set(PageMenu.Big, Sonar, false));
        _m.SetHovered(true);
        Assert.Equal([Clock, Sonar], _m.Current.Contents.Select(c => c.Key));
        _m.OpenMenu(Sonar); // Gizli sayfa da ok tuşundan açılır.
        var menu = _m.Current.Menu!;
        Assert.Equal(Sonar, menu.Page!.Key);
        Assert.Equal([Song, Clock], menu.Pages.Select(c => c.Key));
        Assert.Equal([Sonar], menu.Hidden.Select(c => c.Key));

        Assert.Equal([Song, Clock, Sonar], _m.Available.Select(c => c.Key));

        _m.SetChoices(new([Song, Clock, Sonar], []));
        Assert.Equal([Clock], _m.Current.Contents.Select(c => c.Key));
        ContentKey off = new("off", "kapalı");
        _m.Move([Song, off, Clock, Sonar], Clock, 0);
        Assert.Equal([Clock, Song, off, Sonar], _m.Order);
        Assert.Equal(3, changes);
        Assert.Equal(PageChoices.Default.HiddenInBig, _m.Choices.Set(PageMenu.Big, Sonar, false).Set(PageMenu.Big, Sonar, true).HiddenInBig);
    }

    [Fact]
    public void Extra_content_moves_into_the_big_menu_page()
    {
        ContentKey apps = new("volume", "apps");
        _m.Publish(new ContentEntry(apps, new IslandContent("apps", "Uygulamalar", PanelOnly: true, CompanionOf: Sonar), 0));
        _m.SetHovered(true);
        _m.OpenMenu(Sonar);
        Assert.Equal(apps, _m.Current.Menu!.Extra!.Key);
        Assert.Null(_m.Current.Companion);
        _m.OpenMenu();
        Assert.Null(_m.Current.Menu!.Extra);
    }

    [Fact]
    public void Home_cards_fill_their_rows()
    {
        static ContentEntry Entry(string id, IslandLayout layout = IslandLayout.Auto, ContentKey? replaces = null) => new(new(id, id), new(id, id, Layout: layout, Replaces: replaces), 0);
        ContentEntry song = Entry("song", IslandLayout.Media), clock = Entry("now", IslandLayout.Summary), mixer = Entry("mixer", replaces: new("volume", "volume")), battery = Entry("battery");
        Assert.Equal([new(song, new(0, 0, 4, 1)), new(mixer, new(0, 1, 2, 1)), new(battery, new(2, 1, 2, 1))], IslandMenu.Default([battery, clock, song, mixer]));
        Assert.Equal([new(clock, new(0, 0, 2, 1)), new(Entry("volume"), new(2, 0, 2, 1))], IslandMenu.Default([clock, Entry("mixer"), Entry("volume")]), CardKeys);
        Assert.Empty(IslandMenu.Default([]));
        // Yerine geçilen sayfa sorulunca onun yerini alan gelir; o an olmayan uydurulmaz.
        Assert.Equal((clock, null), (IslandMenu.Find([song, clock], clock.Key), IslandMenu.Find([song], clock.Key)));
        var stand = Entry("yerine") with { Content = Entry("yerine").Content with { Replaces = clock.Key } };
        Assert.Equal(stand, IslandMenu.Find([song, stand], clock.Key));
    }

    private static readonly EqualityComparer<HomeCard> CardKeys = EqualityComparer<HomeCard>.Create(
        (a, b) => (a!.Entry.Key, a.Lyrics, a.Slot) == (b!.Entry.Key, b.Lyrics, b.Slot), c => c.Entry.Key.GetHashCode());

    [Fact]
    public void Panel_only_content_never_enters_the_pills()
    {
        Assert.Equal((IslandMode.Closed, Song), (_m.Current.Mode, _m.Current.Main!.Key));
        Assert.Equal([Song, Clock, Sonar], _m.Current.Contents.Select(c => c.Key));
        _m.Remove(Song);
        Assert.Equal(Clock, _m.Current.Main!.Key);
        _m.Remove(Clock);
        Assert.Null(_m.Current.Main);
    }

    [Fact]
    public void Scrolling_past_an_end_goes_to_the_other_end()
    {
        var turns = new List<int>();
        _m.Changed += s => turns.Add(s.Turn);
        _m.SetHovered(true);
        Assert.Equal(Song, Page);
        _m.ScrollPage(1);
        Assert.Equal((Clock, 1), (Page, _m.Current.PageIndex));
        _m.ScrollPage(5); // Hızlı çevirince uçta durur.
        Assert.Equal((Sonar, 2), (Page, _m.Current.PageIndex));
        turns.Clear();
        _m.ScrollPage(1);
        Assert.Equal((Song, 0), (Page, _m.Current.PageIndex));
        _m.ScrollPage(-1);
        Assert.Equal((Sonar, 2), (Page, _m.Current.PageIndex));
        _m.ScrollPage(-1);
        Assert.Equal(Clock, Page);
        Assert.Equal([1, -1, 0], turns);
    }

    [Fact]
    public void Scrolling_wraps_through_the_notification_page()
    {
        _m.Notify(new(new("n", "1"), new("1", "Bildirim"), TimeSpan.FromSeconds(3)));
        _m.SetHovered(true);
        _m.ScrollPage(-1);
        Assert.Equal((Sonar, 3), (Page, _m.Current.PageIndex));
        _m.ScrollPage(1);
        Assert.True(_m.Current.ShowsNotificationPage);
    }

    [Fact]
    public void A_single_page_does_not_scroll()
    {
        var m = new IslandStateMachine(new ContentOrder([Clock]), idle: Clock);
        m.Publish(Clock, new("now", "12:00"));
        m.SetHovered(true);
        m.ScrollPage(1);
        m.ScrollPage(-1);
        Assert.Equal((Clock, 0), (m.Current.Page!.Key, m.Current.PageIndex));
    }

    [Fact]
    public void Last_page_is_remembered_even_if_it_disappears_for_a_while()
    {
        _m.SetHovered(true);
        _m.ScrollPage(2);
        _m.SetHovered(false);
        _m.SetHovered(true);
        Assert.Equal(Sonar, Page);
        _m.Remove(Sonar);
        Assert.Equal(Song, Page);
        _m.Publish(Sonar, new("mix", "Sonar", PanelOnly: true));
        Assert.Equal(Sonar, Page);
    }

    [Fact]
    public void Moving_a_page_keeps_it_visible_and_does_not_change_the_pills()
    {
        _m.SetHovered(true);
        _m.ScrollPage(2);
        Assert.Equal(-2, _m.MovePage(-5));
        Assert.Equal((Sonar, 0), (Page, _m.Current.PageIndex));
        Assert.Equal([Sonar, Song, Clock], _m.Current.Contents.Select(c => c.Key));
        Assert.Equal(0, _m.MovePage(-1));
        Assert.Equal(Song, _m.Current.Main!.Key);
        Assert.Equal([Sonar, Song, Clock], _m.Order);
        _m.SetHovered(false);
        Assert.Equal((IslandMode.Closed, 0), (_m.Current.Mode, _m.MovePage(1)));
    }

    [Fact]
    public void Panel_opens_on_the_main_pill_until_a_page_is_chosen()
    {
        var m = new IslandStateMachine(new ContentOrder([Sonar, Clock, Song]), idle: Clock);
        m.Publish(Sonar, new("mix", "Sonar", PanelOnly: true));
        m.Publish(Clock, new("now", "12:00"));
        m.Publish(Song, new("1", "Şarkı"));
        m.SetHovered(true);
        Assert.Equal(Song, m.Current.Page!.Key);
    }

    [Fact]
    public void Repeated_notification_replaces_the_shown_one()
    {
        NotificationEntry Volume(string title) => new(new("volume", "level"), new("level", title), TimeSpan.FromSeconds(2));
        _m.Notify(Volume("%10"), transient: true);
        _m.Notify(Volume("%12"), transient: true);
        Assert.Equal("%12", _m.Current.Notification!.Content.Title);
        _m.NotificationExpired();
        Assert.Null(_m.Current.Notification);
    }

    [Fact]
    public void Transient_notification_is_dropped_when_it_cannot_be_shown()
    {
        var n = new NotificationEntry(new("volume", "level"), new("level", "%10"), TimeSpan.FromSeconds(2));
        _m.SetHovered(true);
        _m.Notify(n, transient: true);
        _m.SetHovered(false);
        _m.SetHidden(HideReasons.Fullscreen, true);
        _m.Notify(n, transient: true);
        _m.SetHidden(HideReasons.Fullscreen, false);
        Assert.Null(_m.Current.Notification);
    }

    [Fact]
    public void Closed_or_dragging_panel_does_not_scroll()
    {
        _m.ScrollPage(1);
        _m.Publish(Song, new("1", "Şarkı", Sliders: [new("a", "a", 0)]));
        _m.SetHovered(true);
        Assert.Equal(Song, Page);
        _m.BeginDrag(new(Song, "a"));
        _m.ScrollPage(1);
        _m.EndDrag(1);
        Assert.Equal(Song, Page);
    }

    [Fact]
    public void Notification_is_the_first_page_until_scrolled_away()
    {
        _m.Notify(new(new("n", "1"), new("1", "Bildirim"), TimeSpan.FromSeconds(3)));
        _m.SetHovered(true);
        Assert.Equal(("Bildirim", 0, 4), (_m.Current.Page!.Content.Title, _m.Current.PageIndex, _m.Current.PageCount));
        _m.ScrollPage(1);
        Assert.Equal((Song, 1), (Page, _m.Current.PageIndex));
        _m.ScrollPage(-1);
        Assert.True(_m.Current.ShowsNotificationPage);
    }

    [Fact]
    public void Panel_change_is_reported_once()
    {
        var seen = new List<bool>();
        _m.PanelChanged += seen.Add;
        _m.SetHovered(true);
        _m.Publish(Song, new("1", "Yeni"));
        _m.SetHovered(false);
        Assert.Equal([true, false], seen);
    }

    [Theory]
    [InlineData(new[] { -120 }, new[] { 1 })]
    [InlineData(new[] { 120, 120 }, new[] { -1, -1 })]
    [InlineData(new[] { -40, -40, -40, -40 }, new[] { 0, 0, 1, 0 })]
    [InlineData(new[] { -80, 80, 40 }, new[] { 0, 0, -1 })]
    public void One_notch_is_one_page(int[] deltas, int[] expected)
    {
        var wheel = new WheelSteps();
        Assert.Equal(expected, deltas.Select(wheel.Add));
    }
}
