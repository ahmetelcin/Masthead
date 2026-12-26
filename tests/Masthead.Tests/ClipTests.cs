using Masthead.Core.Clipboard;
using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Core.State;

namespace Masthead.Tests;

public class ClipTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static ClipHistory Filled(int count)
    {
        var history = new ClipHistory();
        for (int i = 1; i <= count; i++)
            history.Add($"metin {i}", Now.AddSeconds(i));
        return history;
    }

    private static ClipImage Image(int bytes, byte fill = 1)
    {
        var png = new byte[bytes];
        Array.Fill(png, fill);
        return new(png, [fill], 640, 480);
    }

    [Theory]
    [InlineData("chrome-extension://nngceckbapebfimnlniiiahkandclblb/popup/index.html\0", true)]
    [InlineData("moz-extension://1234/popup.html", true)]
    [InlineData("https://chrome-extension.example/a", false)]
    [InlineData("https://example.com/?u=chrome-extension://a", false)]
    [InlineData("", false)]
    public void Copies_from_browser_extensions_are_recognised(string url, bool extension) =>
        Assert.Equal(extension, ClipSource.IsExtension(System.Text.Encoding.UTF8.GetBytes(url)));

    [Theory]
    [InlineData("Bitwarden", true)]
    [InlineData("KeePassXC", true)]
    [InlineData("Proton Pass", true)]
    [InlineData("1Password-BrowserSupport", true)]
    [InlineData("zen", false)]
    [InlineData("?", false)]
    public void Listed_programs_are_recognised(string program, bool listed) =>
        Assert.Equal(listed, ClipSource.IsListed(program, ClipSource.DefaultPrograms));

    [Fact]
    public void Short_program_names_must_match_exactly()
    {
        Assert.True(ClipSource.IsListed("cmd", ["CMD"]));
        Assert.False(ClipSource.IsListed("cmdhelper", ["cmd"]));
        Assert.False(ClipSource.IsListed("Bitwarden", []));
    }

    [Fact]
    public void Tooltips_are_not_extension_panels()
    {
        Assert.True(ClipSource.IsExtensionPanel(482, 602));
        Assert.False(ClipSource.IsExtensionPanel(300, 40));
    }

    [Fact]
    public void Keeps_the_last_twenty()
    {
        var items = Filled(25).Items;
        Assert.Equal(20, items.Count);
        Assert.Equal(("metin 25", "metin 6"), (items[0].Text, items[^1].Text));
    }

    [Fact]
    public void Same_copy_moves_to_the_front()
    {
        var history = Filled(3);
        history.Add("metin 1", Now.AddMinutes(1));
        Assert.Equal(["metin 1", "metin 3", "metin 2"], history.Items.Select(c => c.Text));
        history.Add(Image(10), Now.AddMinutes(2));
        history.Add(Image(10), Now.AddMinutes(3));
        Assert.Equal(4, history.Items.Count);
    }

    [Fact]
    public void Pinned_stays_through_overflow_and_clear()
    {
        var history = Filled(1);
        history.TogglePin(history.Items[0].Id);
        for (int i = 2; i <= 30; i++)
            history.Add($"metin {i}", Now.AddSeconds(i));
        Assert.Equal((20, "metin 1"), (history.Items.Count, history.Items[0].Text));
        history.Clear();
        Assert.Equal("metin 1", Assert.Single(history.Items).Text);
    }

    [Fact]
    public void Empty_and_huge_copies_are_skipped()
    {
        var history = new ClipHistory();
        Assert.False(history.Add("  \r\n", Now));
        Assert.False(history.Add(new string('a', ClipHistory.MaxTextLength + 1), Now));
        Assert.False(history.Add(Image(ClipHistory.MaxImageBytes + 1), Now));
        Assert.Empty(history.Items);
    }

    [Fact]
    public void Images_together_have_a_memory_limit()
    {
        var history = new ClipHistory();
        for (byte i = 1; i <= 6; i++)
            history.Add(Image(ClipHistory.MaxImageBytes, i), Now.AddSeconds(i));
        Assert.Equal(4, history.Items.Count);
        Assert.Equal(6, history.Items[0].Image!.Png[0]);
    }

    [Fact]
    public void List_shows_every_item_after_the_island_limits()
    {
        var list = ContentRules.Normalize(ClipContent.List(Filled(20).Items, copied: 19, Now.AddMinutes(5)))!;
        Assert.Equal(20, list.Rows!.Count);
        Assert.Equal(("metin 20", "4 dk"), (list.Rows[0].Label, list.Rows[0].Text));
        Assert.Equal("Kopyalandı", list.Rows[1].Text);
        Assert.Equal(20, ClipContent.Copied(list.Rows[0].Action!));
        Assert.Equal(20, ClipContent.Peeked(list.Rows[0].Peek!));
        Assert.Null(ClipContent.List([], null, Now).Rows); // Boşken de sayfa durur, ne işe yaradığı yazar.
    }

    [Fact]
    public void Long_text_keeps_more_than_a_short_label_in_the_list()
    {
        var history = new ClipHistory();
        history.Add(new string('a', 60), Now);
        Assert.Equal(60, ContentRules.Normalize(ClipContent.List(history.Items, null, Now))!.Rows![0].Label.Length);
    }

    [Fact]
    public async Task Stays_off_until_the_user_turns_it_on()
    {
        await using var host = new ModuleHost(new IslandStateMachine(new ContentOrder([])), _ => { }, (_, _, _) => { });
        var switches = new ModuleSwitches(host, [new("clipboard", "Pano", () => new Idle(), StartsOff: true)], []);
        switches.StartEnabled();
        Assert.False(switches.IsOn("clipboard"));
        switches.Set("clipboard", true);
        Assert.True(switches.IsOn("clipboard"));
        Assert.Equal(["clipboard"], switches.EnabledPlugins);
        Assert.Empty(switches.Disabled);
    }

    private sealed class Idle : IIslandModule
    {
        public string Id => "clipboard";
        public Task StartAsync(IIslandContext context, CancellationToken ct) => Task.CompletedTask;
        public Task OnActionAsync(string contentId, string actionId, CancellationToken ct) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
