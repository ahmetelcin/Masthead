using Masthead.Core.Apps;
using Masthead.Core.Content;
using Masthead.Core.Display;
using Masthead.Core.State;

namespace Masthead.Tests;

public sealed class HomeTests
{
    private static readonly ContentKey A = new("a", "a"), B = new("b", "b"), C = new("c", "c"), D = new("d", "d");

    private static ContentEntry Entry(ContentKey key) => new(key, new(key.ContentId, key.ContentId, PanelOnly: true), 0);

    private static HomeScreens Two() => new([new("1", null, "x", [new(A, 2, 1), new(B, 2, 1)]), new("2", null, "x", [new(C, 4, 1)])], []);

    [Fact]
    public void Cards_take_the_first_place_they_fit()
    {
        // Büyük kartın yanındaki boşluğa sonraki küçük kart girer.
        Assert.Equal([new(0, 0, 3, 2), new(0, 2, 4, 1), new(3, 0, 1, 1), new(3, 1, 1, 1)],
            HomeLayout.Arrange([new(A, 3, 2), new(B, 4, 1), new(C, 1, 1), new(D, 1, 1)]));
        Assert.Equal(30, HomeLayout.RowsOf(HomeLayout.Arrange([.. Enumerable.Repeat(new HomeTile(A, 4, 1), 30)])));
        Assert.Equal(0, HomeLayout.RowsOf([]));
    }

    [Fact]
    public void Sizes_stay_within_their_limits()
    {
        Assert.Equal(new HomeTile(A, 4, 3), HomeLayout.Clamp(new(A, 99, 99)));
        Assert.Equal(new HomeTile(A, 1, 1), HomeLayout.Clamp(new(A, 0, -5)));
        Assert.Equal(2, HomeLayout.Clamp(new(HomeLayout.LyricsCard, 1, 1)).Width);
    }

    [Fact]
    public void Card_with_nothing_to_show_leaves_no_hole()
    {
        var homes = new HomeScreens([new("1", null, "x", [new(A, 2, 1), new(B, 2, 1), new(C, 1, 1)])], []);
        var whole = IslandMenu.Create([Entry(A), Entry(B), Entry(C)], PageChoices.Default, null, homes);
        Assert.Equal([new(0, 0, 2, 1), new(2, 0, 2, 1), new(0, 1, 1, 1)], whole.Cards.Select(c => c.Slot)); // Kullanıcının bıraktığı boşluk durur.
        var part = IslandMenu.Create([Entry(A), Entry(C)], PageChoices.Default, null, homes);
        Assert.Equal([new(0, 0, 2, 1), new(2, 0, 2, 1)], part.Cards.Select(c => c.Slot));
    }

    [Fact]
    public void Shared_card_is_everywhere_with_one_size()
    {
        var homes = Two().Share("1", A, true);
        Assert.Equal([C, A], homes.Find("2")!.Tiles.Select(t => t.Page));
        homes = homes.Resize("2", A, 3, 2).MoveTile("2", A, 0);
        Assert.Equal((new HomeTile(A, 3, 2), new HomeTile(A, 3, 2)), (homes.Find("1")!.Tiles[0], homes.Find("2")!.Tiles[0]));
        var (added, id) = homes.Add();
        Assert.Equal([A], added.Find(id)!.Tiles.Select(t => t.Page));
        // Bir ekrandan kaldırınca ötekinde kalır ve ortaklık biter.
        var removed = homes.RemoveTile("1", A);
        Assert.Equal((false, 1, 2), (removed.IsShared(A), removed.Find("1")!.Tiles.Count, removed.Find("2")!.Tiles.Count));
        Assert.Equal(2, Two().Resize("1", A, 4, 1).Remove("2").Remove("1").Find("1")!.Tiles.Count); // Son ekran silinmez.
        Assert.Equal(4, homes.Add("1").Screens.Layouts[2].Tiles.Sum(t => t.Page == A ? 4 : 0));
    }

    [Fact]
    public void Menu_moves_between_home_screens_and_remembers_the_last()
    {
        var m = new IslandStateMachine(new ContentOrder([A, B, C]), homes: Two());
        foreach (var key in new[] { A, B, C })
            m.Publish(Entry(key));
        m.SetHovered(true);
        m.OpenMenu();
        Assert.Equal((0, 2), (m.Current.Menu!.Home, m.Current.Menu.Cards.Count));
        m.ScrollHome(1);
        m.ScrollHome(1);
        Assert.Equal((1, C), (m.Current.Menu!.Home, m.Current.Menu.Cards.Single().Entry.Key));
        m.OpenMenu(A);
        m.ScrollHome(-1);
        Assert.Equal((A, 1), (m.Current.Menu!.Page!.Key, m.Current.Menu.Home));
        m.OpenMenu();
        Assert.Equal(1, m.Current.Menu!.Home);
        m.SetHomes(m.Homes.Remove("2"));
        Assert.Equal(0, m.Current.Menu!.Home);
    }

    [Fact]
    public void Home_screens_apps_and_speed_are_saved()
    {
        var homes = Two().Share("1", A, true).Describe("1", "  Oyun  ", "\uE7FC");
        var saved = IslandSettings.Empty with { Homes = homes, Apps = [new("Steam", @"C:\Steam\steam.exe")], Screen = ScreenChoice.Default with { Speed = FollowSpeed.Instant } };
        var read = IslandSettings.Parse(saved.Serialize())!;
        Assert.Equal((FollowSpeed.Instant, "Oyun", "\uE7FC"), (read.Screen.Speed, read.Homes.Layouts[0].Name, read.Homes.Layouts[0].Glyph));
        Assert.Equal(homes.Layouts.Select(l => string.Join(',', l.Tiles)), read.Homes.Layouts.Select(l => string.Join(',', l.Tiles)));
        Assert.Equal([A], read.Homes.Shared);
        Assert.Equal(saved.Apps, read.Apps);
        var old = IslandSettings.Parse("{}")!;
        Assert.Equal((FollowSpeed.Fast, 0, 0), (old.Screen.Speed, old.Homes.Layouts.Count, old.Apps.Count));
        var broken = IslandSettings.Parse("""{"homes":[null,{"id":""},{"id":"1","glyph":"uzun","tiles":[null,{"module":"a"},{"module":"a","content":"a","width":50}]}],"apps":[{"name":"x","target":"https://a.b/c.exe"}]}""")!;
        Assert.Equal((1, new HomeTile(A, 4, 1), 0), (broken.Homes.Layouts.Count, broken.Homes.Layouts[0].Tiles.Single(), broken.Apps.Count));
    }

    [Theory]
    [InlineData(@"C:\Oyun\oyun.exe", true)]
    [InlineData(@"C:\Users\a\Desktop\Oyun.LNK", true)]
    [InlineData(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", true)]
    [InlineData(@"shell:AppsFolder\", false)]
    [InlineData(@"\\sunucu\a.exe", false)]
    [InlineData("https://ornek.com/a.exe", false)]
    [InlineData(@"C:\a.bat", false)]
    [InlineData("C:\\a.exe\" /c \"b.exe", false)]
    [InlineData(null, false)]
    public void Only_programs_on_this_computer_can_be_pinned(string? target, bool valid) => Assert.Equal(valid, AppPin.IsValid(target));

    [Fact]
    public void Pinned_apps_become_one_page()
    {
        Assert.Null(AppContent.Build([], _ => null));
        var page = ContentRules.Normalize(AppContent.Build([.. Enumerable.Range(0, 60).Select(i => new AppPin($"p{i}", $@"C:\{i}.exe"))], _ => null))!;
        Assert.Equal((AppContent.Max, 7), (page.Rows!.Count, AppContent.Opened(page.Rows[7].Action!)));
        Assert.Null(AppContent.Opened("open:-1"));
    }
}
