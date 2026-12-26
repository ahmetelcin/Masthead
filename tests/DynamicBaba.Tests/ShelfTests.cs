using DynamicBaba.Core.Content;
using DynamicBaba.Core.Shelf;
using DynamicBaba.Core.State;

namespace DynamicBaba.Tests;

public class ShelfTests
{
    private static ShelfFile File(string name, long? size = 10) => new($@"C:\a\{name}", size);

    [Fact]
    public void Newest_is_first_and_the_same_file_is_not_repeated()
    {
        var shelf = new FileShelf();
        shelf.Add([File("a.txt"), File("b.txt")]);
        shelf.Add([File("B.TXT"), File("c.txt")]);
        Assert.Equal(["B.TXT", "c.txt", "a.txt"], shelf.Files.Select(f => f.Name));
        Assert.Equal(3, shelf.Files.Select(f => f.Id).Distinct().Count());
        shelf.Remove(shelf.Files[0].Id);
        shelf.Keep(f => f.Name != "c.txt");
        Assert.Equal("a.txt", Assert.Single(shelf.Files).Name);
    }

    [Fact]
    public void Only_twenty_fit_and_the_rest_is_told()
    {
        var shelf = new FileShelf();
        shelf.Add(Enumerable.Range(0, 25).Select(i => File($"{i}.txt")));
        Assert.Equal((FileShelf.Max, 5), (shelf.Files.Count, shelf.LeftOut));
        var list = ContentRules.Normalize(ShelfContent.List(shelf.Files, shelf.LeftOut, false))!;
        Assert.Equal("20 · 5 dosya sığmadı", list.Text);
        // "Hepsini" satırı son dosyayı listeden düşürmez.
        Assert.Equal(FileShelf.Max + 1, list.Rows!.Count);
        Assert.Equal(FileShelf.Max, list.Rows[0].Files!.Count);
        Assert.Equal([@"C:\a\0.txt"], list.Rows[1].Files!);
        shelf.Clear();
        Assert.Null(ShelfContent.List(shelf.Files, shelf.LeftOut, false));
    }

    [Theory]
    [InlineData(0, "0 bayt")]
    [InlineData(999, "999 bayt")]
    [InlineData(1000, "1 KB")]
    [InlineData(1_572_864, "1,5 MB")]
    [InlineData(1_048_000_000, "999 MB")]
    [InlineData(3_221_225_472, "3 GB")]
    public void Sizes_are_short(long bytes, string expected) => Assert.Equal(expected, ShelfContent.Size(bytes));

    [Fact]
    public void Folder_and_drive_have_names()
    {
        Assert.Equal("Belgeler", new ShelfFile(@"C:\a\Belgeler\", null).Name);
        Assert.Equal(@"D:\", new ShelfFile(@"D:\", null).Name);
        Assert.Equal("Klasör", ShelfContent.List([File("x", null)], 0, false)!.Rows!.Single().Text);
        Assert.Equal(7, ShelfContent.Peeked("peek:7"));
        Assert.Null(ShelfContent.Peeked("open"));
    }

    [Fact]
    public void Held_file_opens_the_shelf_even_if_its_page_is_hidden()
    {
        var clock = new ContentKey("clock", "now");
        var m = new IslandStateMachine(new ContentOrder([]), idle: clock);
        m.Publish(clock, new("now", "14:32"));
        m.Publish(ShelfContent.Page, ShelfContent.List([], 0, dropping: true)!);
        m.SetChoices(m.Choices.Set(PageMenu.Small, ShelfContent.Page, false));
        m.SetDropping(ShelfContent.Page);
        Assert.Equal((IslandMode.Expanded, ShelfContent.Page), (m.Current.Mode, m.Current.Page!.Key));
        m.SetDropping(null);
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
        m.SetHidden(HideReasons.Fullscreen, true);
        m.SetDropping(ShelfContent.Page);
        Assert.Equal(IslandMode.Hidden, m.Current.Mode);
        m.SetHidden(HideReasons.Fullscreen, false);
        Assert.Equal(IslandMode.Closed, m.Current.Mode);
    }

    [Fact]
    public void Shelf_stays_open_while_the_mouse_is_still_there()
    {
        var clock = new ContentKey("clock", "now");
        var m = new IslandStateMachine(new ContentOrder([]), idle: clock);
        m.Publish(clock, new("now", "14:32"));
        m.Publish(ShelfContent.Page, ShelfContent.List([File("a.txt")], 0, false)!);
        m.SetDropping(ShelfContent.Page);
        m.SetHovered(true);
        m.SetDropping(null);
        Assert.Equal((IslandMode.Expanded, ShelfContent.Page), (m.Current.Mode, m.Current.Page!.Key));
    }
}
