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
    [InlineData("zen", false)]
    [InlineData("?", false)]
    public void Password_managers_are_recognised(string program, bool manager) => Assert.Equal(manager, ClipSource.IsPasswordManager(program));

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

public class ClipPrivacyTests
{
    // Kaynakta gerçek anahtara benzeyen bütün bir yazı durmasın diye parça parça.
    [Theory]
    [InlineData("4111 1111 1111 1111", true)]
    [InlineData("kart: 5555555555554444, son", true)]
    [InlineData("3782-822463-10005", true)]
    [InlineData("9792-0300-0000-0000", true)]
    [InlineData("4111 1111 1111 1112", false)]
    [InlineData("1234567812345670", false)]
    [InlineData("41111111111111111", false)]
    [InlineData("0532 411 11 11", false)]
    [InlineData("TR33 0006 1005 1978 6457 8413 26", false)]
    [InlineData("sk-kısa ve ghp_ hakkında bir yazı", false)]
    [InlineData("https://example.com/task-abcdefghijklmnopqrstuvwxyz", false)]
    [InlineData("", false)]
    public void Card_numbers_are_recognised(string text, bool secret) => Assert.Equal(secret, ClipSecret.IsIn(text));

    [Theory]
    [InlineData("sk-", 40)]
    [InlineData("ghp_", 36)]
    [InlineData("github_pat_", 40)]
    [InlineData("AKIA", 16)]
    [InlineData("AIza", 35)]
    [InlineData("GOCSPX-", 28)]
    [InlineData("npm_", 36)]
    public void Access_keys_are_recognised(string prefix, int length) =>
        Assert.True(ClipSecret.IsIn($"KEY={prefix}{new string('A', length)}\n"));

    [Fact]
    public void Private_key_files_and_tokens_are_recognised()
    {
        Assert.True(ClipSecret.IsIn("-----BEGIN OPENSSH " + "PRIVATE KEY-----\nabc"));
        Assert.True(ClipSecret.IsIn("-----BEGIN " + "PRIVATE KEY-----\nabc"));
        Assert.False(ClipSecret.IsIn("-----BEGIN PUBLIC KEY-----\nabc"));
        Assert.True(ClipSecret.IsIn("Bearer " + "eyJ" + new string('a', 20) + ".eyJ" + new string('b', 20) + "." + new string('c', 20)));
    }

    [Fact]
    public void Long_text_is_checked_quickly()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (string part in new[] { "eyJ", "1111 ", "4111-", "sk-a ", "eyJaaaaaaaaaaa.", "-----BEGIN " })
            ClipSecret.IsIn(string.Concat(Enumerable.Repeat(part, ClipHistory.MaxTextLength / part.Length)));
        Assert.True(watch.ElapsedMilliseconds < 3000, $"{watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void Old_copies_expire_but_pinned_ones_stay()
    {
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        var history = new ClipHistory();
        history.Add("sabit", now);
        history.Add("eski", now);
        history.Add("yeni", now.AddMinutes(50));
        history.TogglePin(1);
        Assert.False(history.Expire(now));
        Assert.True(history.Expire(now.AddMinutes(1)));
        Assert.Equal(["sabit", "yeni"], history.Items.Select(c => c.Text));
    }

    [Fact]
    public void Choices_are_saved()
    {
        var clips = new ClipSettings(false, ClipKeep.UntilClosed);
        Assert.Equal(clips, IslandSettings.Parse((IslandSettings.Empty with { Clips = clips }).Serialize())!.Clips);
        Assert.Equal((true, TimeSpan.FromHours(1)), (IslandSettings.Parse("{}")!.Clips.SkipSecrets, IslandSettings.Parse("{}")!.Clips.Lifetime));
        Assert.Null(clips.Lifetime);
    }
}
