using Masthead.Core.Content;
using Masthead.Core.Todos;

namespace Masthead.Tests;

public class TodoTests
{
    private static TodoList With(params string[] texts)
    {
        var list = new TodoList();
        foreach (string text in texts)
            Assert.True(list.Add(text));
        return list;
    }

    private static string[] Names(TodoList list) => [.. list.Items.Select(i => (i.Done ? "x " : "") + i.Text)];

    [Fact]
    public void New_items_come_first_and_done_ones_go_below()
    {
        var list = With("a", "b", "  c\r\nd ");
        Assert.Equal(["c d", "b", "a"], Names(list));
        list.Toggle(3);
        list.Toggle(1);
        Assert.Equal(["b", "x a", "x c d"], Names(list));
        list.Toggle(3);
        Assert.Equal(["c d", "b", "x a"], Names(list));
        list.Remove(2);
        list.ClearDone();
        Assert.Equal(["c d"], Names(list));
        list.Toggle(99);
        Assert.False(list.Add("  "));
        Assert.Equal(["c d"], Names(list));
    }

    [Fact]
    public void The_list_has_a_limit()
    {
        var list = With([.. Enumerable.Range(1, TodoList.Max).Select(i => $"{i}")]);
        Assert.False(list.Add("fazla"));
        Assert.Equal(TodoList.Max, ContentRules.Normalize(TodoContent.List(list))!.Rows!.Count);
        Assert.Null(TodoContent.Entry(list, null, false).Reply);
        Assert.NotNull(TodoContent.Entry(list, null, false).Text);
        Assert.Equal(TodoList.MaxText, With(new string('a', 500)).Items[0].Text.Length);
    }

    [Fact]
    public void The_list_survives_a_restart()
    {
        var list = With("süt al", "\"tırnak\"");
        list.Toggle(1);
        var loaded = TodoList.Parse(list.Serialize());
        Assert.Equal(list.Items, loaded.Items);
        Assert.True(loaded.Add("yeni"));
        Assert.Equal(3, loaded.Items[0].Id);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData("{", 0)]
    [InlineData("null", 0)]
    [InlineData("""[null,{"Id":1},{"Id":0,"Text":"a"},{"Id":2,"Text":"b"},{"Id":2,"Text":"c"}]""", 1)]
    public void Broken_files_are_tolerated(string? json, int count) => Assert.Equal(count, TodoList.Parse(json).Items.Count);

    [Fact]
    public void Rows_can_be_ticked_and_peeked()
    {
        var list = With("a", "b");
        Assert.Null(TodoContent.List(list).Actions);
        list.Toggle(1);
        var page = ContentRules.Normalize(TodoContent.List(list))!;
        Assert.Equal([false, true], page.Rows!.Select(r => r.Done));
        Assert.Equal((2, 2), (TodoContent.Toggled(page.Rows![0].Action!), TodoContent.Peeked(page.Rows[0].Peek!)));
        Assert.Equal(TodoContent.ClearAction, page.Actions!.Single().Id);
        Assert.Null(TodoContent.Toggled(TodoContent.ClearAction));
        var entry = TodoContent.Entry(list, list.Find(2), false);
        Assert.Equal(("b", "2", TodoContent.Page), (entry.Text, entry.OfRow, entry.CompanionOf));
        Assert.Null(TodoContent.List(new TodoList()).Rows);
    }
}
