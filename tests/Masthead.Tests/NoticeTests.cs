using Masthead.Core.Content;
using Masthead.Core.Notifications;
using Masthead.Core.State;

namespace Masthead.Tests;

public class NoticeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly NoticeApp Chat = new("chat", "Discord"), Mail = new("mail", "Posta");
    private static readonly ContentKey InboxKey = new("notices", NoticeContent.InboxId);

    private static AppNotice Notice(uint id, NoticeApp? app = null, string text = "naber") =>
        new(id, app ?? Chat, "Ahmet", text, Now.AddSeconds(id - 100.0));

    [Fact]
    public void Only_notices_after_the_first_read_pop_up()
    {
        var inbox = new NoticeInbox();
        Assert.Empty(inbox.Update([Notice(1), Notice(2)], NoticeSettings.Default, Now));
        var burst = Assert.Single(inbox.Update([Notice(1), Notice(2), Notice(3)], NoticeSettings.Default, Now));
        Assert.Equal(("n3", 3u, 1), (burst.ContentId, burst.Latest.Id, burst.Notices.Count));
        Assert.Equal([3u, 2u, 1u], inbox.All.Select(n => n.Id));
        Assert.Empty(inbox.Update(inbox.All, NoticeSettings.Default, Now));
    }

    [Fact]
    public void Quick_notices_of_one_app_share_a_pill()
    {
        var inbox = new NoticeInbox();
        inbox.Update([], NoticeSettings.Default, Now);
        inbox.Update([Notice(1)], NoticeSettings.Default, Now);
        var both = inbox.Update([Notice(1), Notice(2), Notice(3, Mail)], NoticeSettings.Default, Now.AddSeconds(3));
        Assert.Equal([("n3", 1), ("n1", 2)], both.Select(b => (b.ContentId, b.Notices.Count)));
        var pill = NoticeContent.Pill(both[1], NoticeSettings.Default);
        Assert.Equal(("Discord · 2 yeni", "Ahmet: naber"), (pill.Title, pill.Text));
        var later = Assert.Single(inbox.Update([Notice(1), Notice(2), Notice(4)], NoticeSettings.Default, Now.AddSeconds(30)));
        Assert.Equal(("n4", 1), (later.ContentId, later.Notices.Count));
    }

    [Fact]
    public void Muted_and_hidden_apps_stay_quiet()
    {
        var inbox = new NoticeInbox();
        var settings = NoticeSettings.Default.Toggle(Mail);
        inbox.Update([], settings, Now);
        inbox.ToggleMute(Chat.Id, Now);
        Assert.Empty(inbox.Update([Notice(1), Notice(2, Mail)], settings, Now));
        Assert.Equal([1u], inbox.Visible(settings).Select(n => n.Id));
        Assert.Single(inbox.Update([Notice(1), Notice(3)], settings, Now + NoticeInbox.MuteTime));
        Assert.Empty(settings.Toggle(Mail).Hidden);
    }

    [Fact]
    public void Notice_read_elsewhere_is_withdrawn_once()
    {
        var inbox = new NoticeInbox();
        inbox.Update([], NoticeSettings.Default, Now);
        inbox.Update([Notice(1)], NoticeSettings.Default, Now);
        Assert.Empty(inbox.TakeGone());
        inbox.Update([], NoticeSettings.Default, Now);
        Assert.Equal(["n1"], inbox.TakeGone());
        Assert.Empty(inbox.TakeGone());
    }

    [Theory]
    [InlineData("Doğrulama kodunuz: 482913", "482913")]
    [InlineData("Your code is 123-456.", "123456")]
    [InlineData("G-Mail kodu 4821, kimseyle paylaşma", "4821")]
    [InlineData("Şifreniz 551 204", "551204")]
    [InlineData("Toplantı 1430 numaralı odada", null)]
    [InlineData("İndirim kodu ile 1500 TL kazan", null)]
    [InlineData("Kodu 0532 111 22 33 numarasından al", null)]
    [InlineData("naber", null)]
    public void Code_is_found_only_when_the_text_mentions_one(string text, string? expected) =>
        Assert.Equal(expected, OneTimeCode.Find(text));

    [Fact]
    public void Short_app_buttons_stay_on_the_page_long_ones_go_below()
    {
        var one = new NoticeBurst("n1", [Notice(1) with { Buttons = ["Eklentileri güncelle"] }]);
        Assert.Contains(NoticeContent.Pill(one, NoticeSettings.Default).Actions!, a => a.Label == "Eklentileri güncelle");
        Assert.Null(NoticeContent.Buttons(one, InboxKey, NoticeSettings.Default));
        var two = new NoticeBurst("n1", [Notice(1) with { Buttons = ["Okundu işaretle", "Sessize al"] }]);
        Assert.DoesNotContain(NoticeContent.Pill(two, NoticeSettings.Default).Actions!, a => a.Label == "Sessize al");
        Assert.Equal(2, NoticeContent.Buttons(two, InboxKey, NoticeSettings.Default)!.Actions!.Count);
    }

    [Fact]
    public void Hidden_text_leaks_nowhere()
    {
        var settings = NoticeSettings.Default with { HideText = true };
        var notice = Notice(1, text: "gizli kod 1234") with { Title = "gizli" };
        IslandContent[] all = [NoticeContent.Pill(new("n1", [notice, notice]), settings), NoticeContent.Pill(new("n1", [notice]), settings),
            NoticeContent.Inbox([notice], settings, Now)!, NoticeContent.Detail(notice, InboxKey, settings, false)];
        foreach (var c in all)
        {
            string shown = string.Join('|', [c.Title, c.Text ?? "", .. (c.Actions ?? []).Select(a => a.Label), .. (c.Rows ?? []).Select(r => r.Label + r.Note)]);
            Assert.DoesNotContain("gizli", shown, StringComparison.Ordinal);
            Assert.DoesNotContain("1234", shown, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Inbox_row_leads_back_to_its_notice()
    {
        var content = ContentRules.Normalize(NoticeContent.Inbox([.. Enumerable.Range(1, 20).Select(i => Notice((uint)i))], NoticeSettings.Default, Now))!;
        Assert.Equal((8, "20"), (content.Rows!.Count, content.Text));
        Assert.Equal((1u, 1u), (NoticeContent.Opened(content.Rows[0].Action!), NoticeContent.Peeked(content.Rows[0].Peek!)));
        Assert.Null(NoticeContent.Opened("open"));
    }

    [Fact]
    public void Toast_buttons_are_read_from_its_xml()
    {
        var toast = ToastXml.Parse("""
            <toast launch="sohbet=5"><visual/><actions>
              <action content="Okundu" arguments="oku" activationType="background"/>
              <action content="Site" arguments="https://example.com" activationType="protocol"/>
              <action content="Dosya" arguments="file:///C:/x.exe" activationType="protocol"/>
              <action content="Arama" arguments="search-ms:query=x&amp;crumb=location:\\\\kotu\\a" activationType="protocol"/>
              <action content="Tanı" arguments="MS-MSDT:/id x" activationType="protocol"/>
              <action content="Katıl" arguments="discord://join/1" activationType="protocol"/>
              <action content="Ertele" arguments="snooze" activationType="system"/>
              <action content="Ayar" arguments="a" placement="contextMenu"/>
            </actions></toast>
            """);
        Assert.Equal(new("", ToastActivation.App, "sohbet=5"), toast.Launch);
        Assert.Equal([new("Okundu", ToastActivation.App, "oku"), new("Site", ToastActivation.Uri, "https://example.com"), new("Katıl", ToastActivation.Uri, "discord://join/1")], toast.Buttons);
    }

    [Theory]
    [InlineData("""<input id="t" type="text" placeHolderContent="Yaz"/><action content="Gönder" arguments="g" hint-inputId="t"/><action content="Okundu" arguments="o"/>""", "g", 1)]
    [InlineData("""<input id="t" type="text" placeHolderContent="Yaz"/><action content="Gönder" arguments="g"/>""", "g", 0)]
    [InlineData("""<input id="t" type="text"/><action content="Gönder" arguments="g"/><action content="Okundu" arguments="o"/>""", null, 0)]
    [InlineData("""<input id="s" type="selection"/><action content="Ertele" arguments="e" hint-inputId="s"/>""", null, 0)]
    [InlineData("""<input id="t" type="text"/><input id="s" type="selection"/><action content="Gönder" arguments="g"/>""", null, 0)]
    public void Reply_is_offered_only_when_the_send_button_is_certain(string actions, string? argument, int buttons)
    {
        var toast = ToastXml.Parse($"<toast><actions>{actions}</actions></toast>");
        Assert.Equal(argument is null ? null : new ToastReply("t", "Yaz", argument), toast.Reply);
        Assert.Equal(buttons, toast.Buttons.Count);
    }

    [Fact]
    public void Reply_box_belongs_to_one_notice()
    {
        var notice = Notice(7) with { Reply = "" };
        var detail = NoticeContent.Detail(notice, InboxKey, NoticeSettings.Default, false);
        Assert.Equal((7u, "Yanıtla…"), (NoticeContent.Replied(detail.Reply!.Id), detail.Reply.Placeholder));
        Assert.Contains(NoticeContent.Inbox([notice], NoticeSettings.Default, Now)!.Rows!, r => r.Id == detail.OfRow);
        var burst = new NoticeBurst("n1", [notice, Notice(1)]);
        Assert.Equal(detail.Reply, NoticeContent.Buttons(burst, InboxKey, NoticeSettings.Default)!.Reply);
        Assert.Null(NoticeContent.Buttons(burst, InboxKey, NoticeSettings.Default with { HideText = true }));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<toast")]
    [InlineData("<!DOCTYPE toast [<!ENTITY a 'b'>]><toast launch='&a;'/>")]
    public void Broken_toast_is_empty(string xml) => Assert.Equal(ToastXml.Empty, ToastXml.Parse(xml));
}

public class UnderTests
{
    private static readonly ContentKey Song = new("spotify", "song");
    private readonly IslandStateMachine _m = new(new ContentOrder([]));

    private static NotificationEntry Entry(string id, string title = "") => new(new("m", id), new(id, title), TimeSpan.FromSeconds(2));
    private (string?, string?) Shown => (_m.Current.Notification?.Key.ContentId, _m.Current.Under?.Key.ContentId);

    [Fact]
    public void Volume_moves_under_an_arriving_notice()
    {
        _m.Notify(Entry("volume"), transient: true);
        Assert.Equal(("volume", null), Shown);
        _m.Notify(Entry("chat"));
        Assert.Equal(("chat", "volume"), Shown);
        _m.Notify(Entry("volume", "%60"), transient: true);
        Assert.Equal("%60", _m.Current.Under!.Content.Title);
        _m.UnderExpired();
        Assert.Equal(("chat", null), Shown);
    }

    [Fact]
    public void Volume_shows_under_a_notice_at_once_and_outlives_it()
    {
        _m.Notify(Entry("chat"));
        _m.Notify(Entry("volume"), transient: true);
        Assert.Equal(("chat", "volume"), Shown);
        _m.NotificationExpired();
        Assert.Equal(("volume", null), Shown);
        _m.NotificationExpired();
        Assert.Equal(IslandMode.Closed, _m.Current.Mode);
    }

    [Fact]
    public void A_removed_notice_also_leaves_from_below()
    {
        _m.Notify(Entry("volume"), transient: true);
        _m.Notify(Entry("chat"));
        _m.Remove(new("m", "volume"));
        Assert.Equal(("chat", null), Shown);
    }

    [Fact]
    public void Next_notice_keeps_the_volume_under_it()
    {
        _m.Notify(Entry("a"));
        _m.Notify(Entry("b"));
        _m.Notify(Entry("volume"), transient: true);
        _m.NotificationExpired();
        Assert.Equal(("b", "volume"), Shown);
        _m.SetHovered(true);
        Assert.Null(_m.Current.Under);
        _m.SetHovered(false);
        Assert.Equal((null, null), Shown);
    }

    [Fact]
    public void Lyrics_below_give_way_to_the_volume()
    {
        _m.Publish(Song, new("song", "Şarkı", Layout: IslandLayout.Media, Playing: true, Timeline: new(TimeSpan.FromSeconds(9), TimeSpan.Zero),
            Lyrics: Masthead.Core.Media.Lyrics.Parse("[00:01]söz")));
        _m.Notify(Entry("chat"));
        Assert.NotNull(_m.Current.ClosedLyrics);
        _m.Notify(Entry("volume"), transient: true);
        Assert.Null(_m.Current.ClosedLyrics);
        _m.UnderExpired();
        Assert.NotNull(_m.Current.ClosedLyrics);
    }

    [Fact]
    public void Message_during_a_game_does_not_pop_up_later()
    {
        _m.SetHidden(HideReasons.Fullscreen, true);
        _m.Notify(Entry("chat"), dropWhenHidden: true);
        _m.Notify(Entry("battery"));
        _m.SetHidden(HideReasons.Fullscreen, false);
        Assert.Equal(("battery", null), Shown);
        _m.Remove(new("m", "battery"));
        Assert.Equal((null, null), Shown);
    }

    [Fact]
    public void Typing_keeps_the_island_open_and_the_page_still()
    {
        _m.Publish(Song, new("song", "Şarkı"));
        _m.Publish(new("m", "x"), new("x", "Başka"));
        _m.SetTyping(true);
        Assert.False(_m.Current.Typing); // Kapalı adada kutu yok.
        _m.SetHovered(true);
        _m.SetTyping(true);
        _m.SetHovered(false);
        _m.ScrollPage(1);
        Assert.Equal((IslandMode.Expanded, 0), (_m.Current.Mode, _m.Current.PageIndex));
        _m.SetTyping(false);
        Assert.NotEqual(IslandMode.Expanded, _m.Current.Mode);
        _m.SetHovered(true);
        _m.SetTyping(true);
        _m.SetHidden(HideReasons.Fullscreen, true);
        Assert.False(_m.Current.Typing);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Newer_message_waits_only_while_typing(bool stays)
    {
        _m.Notify(Entry("chat", "eski"));
        _m.SetHovered(true);
        _m.Notify(Entry("chat", "yeni"));
        Assert.Equal("yeni", _m.Current.Page!.Content.Title);
        _m.SetTyping(true);
        _m.Notify(Entry("chat", "en yeni"));
        Assert.Equal("yeni", _m.Current.Page!.Content.Title);
        _m.SetHovered(stays);
        _m.SetTyping(false);
        Assert.Equal(("en yeni", stays ? IslandMode.Expanded : IslandMode.Notification), (_m.Current.Notification!.Content.Title, _m.Current.Mode));
    }

    [Fact]
    public void Open_notice_shows_its_own_second_menu()
    {
        _m.Publish(Song, new("song", "Şarkı"));
        _m.Publish(new("m", "buttons"), new("buttons", "", CompanionOf: new("m", "chat"), PanelOnly: true));
        _m.Notify(Entry("chat"));
        _m.SetHovered(true);
        Assert.Equal("buttons", _m.Current.Companion?.Key.ContentId);
        _m.ScrollPage(1);
        Assert.Null(_m.Current.Companion);
    }

    [Theory]
    [InlineData("", true, 5, false)]
    [InlineData("reminder", true, 5, false)] // Rahatsız etmeyin'i delen tür.
    [InlineData("urgent", true, 5, false)]
    [InlineData("incomingCall", true, 0, true)]
    [InlineData("alarm", true, 5, true)]
    [InlineData("alarm", true, 90, false)]
    [InlineData("", false, 0, false)] // Ada henüz okumamış olabilir.
    [InlineData("", false, 5, true)]
    public void Windows_banner_stays_only_when_the_island_cannot_replace_it(string scenario, bool readable, int age, bool needed)
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        Assert.Equal(needed, BannerRule.Needed([new(7, now.AddSeconds(-age), scenario)], new HashSet<uint>(readable ? [7] : []), now));
        Assert.Equal(scenario, ToastXml.Parse($"<toast scenario='{scenario}'/>").Scenario);
        Assert.Equal("", ToastXml.Parse("<toast/>").Scenario);
    }
}

public class NoticeToneTests
{
    private static NoticeBurst Burst(bool rings) => new("n1", [new(1, new("chat", "Sohbet"), "", "", DateTimeOffset.UnixEpoch, Rings: rings)]);

    [Theory]
    [InlineData("<toast/>", true)]
    [InlineData("<toast><audio/></toast>", true)]
    [InlineData("<toast><audio silent='false'/></toast>", true)]
    [InlineData("<toast><audio silent='true'/></toast>", false)]
    [InlineData("<toast><audio src='ms-winsoundevent:Notification.IM'/></toast>", true)]
    [InlineData("<toast><audio src='ms-winsoundevent:Notification.Looping.Call2'/></toast>", false)]
    [InlineData("<toast><audio src='ms-appx:///ding.wav'/></toast>", false)]
    [InlineData("<toast scenario='reminder'/>", true)]
    [InlineData("<toast scenario='incomingCall'/>", false)]
    [InlineData("<toast scenario='alarm'/>", false)]
    public void Only_the_standard_windows_sound_is_replaced(string xml, bool standard) =>
        Assert.Equal(standard, ToastXml.Parse(xml).PlaysStandardSound);

    [Fact]
    public void Rings_once_for_a_flood_and_never_for_a_silent_notice()
    {
        Assert.True(NoticeTone.Rings([Burst(false), Burst(true)], null));
        Assert.False(NoticeTone.Rings([Burst(true)], TimeSpan.FromSeconds(1)));
        Assert.True(NoticeTone.Rings([Burst(true)], TimeSpan.FromSeconds(3)));
        Assert.False(NoticeTone.Rings([Burst(false)], null));
        Assert.False(NoticeTone.Rings([], null));
    }

    [Fact]
    public void Volume_changes_samples_but_not_the_header()
    {
        byte[] wav = [.. Enumerable.Repeat((byte)7, 44), .. BitConverter.GetBytes((short)-1000), .. BitConverter.GetBytes((short)500)];
        byte[] half = NoticeTone.Scale(wav, 0.5);
        Assert.Equal(wav[..44], half[..44]);
        Assert.Equal((-500, 250), (BitConverter.ToInt16(half, 44), BitConverter.ToInt16(half, 46)));
    }

    [Theory]
    [InlineData(null, "uclu-pes")]
    [InlineData("jeton", "jeton")]
    [InlineData("silinmis", "uclu-pes")]
    [InlineData("windows", null)]
    public void Saved_tone_is_read(string? saved, string? expected)
    {
        string json = saved is null ? "{}" : $$"""{"noticeTone":"{{saved}}","noticeVolume":"High"}""";
        var read = IslandSettings.Parse(json)!.Notices!;
        Assert.Equal(expected, read.Tone);
        Assert.Equal(read, IslandSettings.Parse(new IslandSettings([], null, [], Notices: read).Serialize())!.Notices! with { Hidden = read.Hidden });
    }

    [Fact]
    public void Every_tone_has_a_16_bit_mono_recording()
    {
        Assert.Contains(NoticeTone.All, t => t.Id == NoticeSettings.DefaultTone);
        string folder = Path.Combine(AppContext.BaseDirectory, "Tones");
        Assert.Equal(NoticeTone.All.Select(t => t.Id).Order(StringComparer.Ordinal), Directory.GetFiles(folder).Select(f => Path.GetFileNameWithoutExtension(f)!).Order(StringComparer.Ordinal));
        Assert.All(Directory.GetFiles(folder), f =>
        {
            byte[] wav = File.ReadAllBytes(f);
            Assert.Equal((1, 16, "data"), (wav[22], wav[34], System.Text.Encoding.ASCII.GetString(wav, 36, 4)));
        });
    }

    [Fact]
    public void First_notice_of_an_app_is_announced_once()
    {
        var options = new NoticeOptions(NoticeSettings.Default);
        int found = 0;
        options.AppFound += () => found++;
        options.Saw([new("a", "A")]);
        options.Saw([new("a", "A")]);
        options.Saw([]);
        Assert.Equal(1, found);
        options.Saw([new("a", "A"), new("b", "B")]);
        Assert.Equal(2, found);
    }
}
