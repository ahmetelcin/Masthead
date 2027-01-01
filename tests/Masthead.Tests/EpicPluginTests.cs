using Masthead.Core.Content;
using Masthead.Epic;

namespace Masthead.Tests;

public sealed class EpicPluginTests
{
    private static string Line(string id, string artifact, string extra = "\"complete\":true", string space = "ns1", string program = "Game.exe") =>
        $$"""{"installationId":"{{id}}","dir":"C:\\Games\\{{artifact}}","namespace":"{{space}}","itemId":"item1","artifactId":"{{artifact}}","launchExecutable":"{{program}}",{{extra}}}""";

    private static readonly Dictionary<string, string> Titles = new() { ["Heather"] = "Red Dead Redemption 2" };

    [Fact]
    public void Last_record_of_an_install_counts()
    {
        string text = string.Join("\n", """{"version":1,"writtenAt":"2026-12-29T19:10:52Z","entries":10}""", Line("a", "Heather"),
            Line("b", "New", "\"complete\":false"), Line("c", "Updating", "\"complete\":false,\"version\":\"1.0\""), Line("d", "Tool", program: ""),
            Line("e", "Plugin", "\"complete\":true,\"parentInstallationId\":\"a\""), Line("f", "Fab", "\"complete\":true,\"isFab\":true"),
            Line("g", "Gone"), Line("g", "Gone", "\"complete\":false"), "{ broken", "[]", "", Line("a", "Heather", program: "Play.exe"));
        var installs = EpicFiles.Installs(text);
        Assert.Equal(["Heather", "Updating"], installs.Select(i => i.Id));
        Assert.Equal(("Play.exe", "ns1:item1:Heather", @"C:\Games\Heather"), (installs[0].Program, installs[0].Key, installs[0].Folder));
    }

    [Fact]
    public void Ids_that_could_change_the_address_are_refused()
    {
        Assert.Empty(EpicFiles.Installs(Line("a", "x?action=other")));
        Assert.Empty(EpicFiles.Installs(Line("a", "ok", space: "a/b")));
        Assert.Equal("com.epicgames.launcher://apps/ns1%3Aitem1%3AHeather?action=launch&silent=true", EpicFiles.Link(EpicFiles.Installs(Line("a", "Heather"))[0]));
    }

    [Fact]
    public void Old_launcher_files_are_read()
    {
        const string item = """{"bIsIncompleteInstall":false,"bIsApplication":true,"LaunchExecutable":"Bin/Game.exe","DisplayName":"Old Game","InstallLocation":"D:\\Old","InstallSize":1073741824,"CatalogNamespace":"n","CatalogItemId":"i","AppName":"Old"}""";
        var install = EpicFiles.Manifest(item)!;
        Assert.Equal(("Old", "Old Game", 1L << 30), (install.Id, install.Name, install.Size));
        Assert.Null(EpicFiles.Manifest(item.Replace("\"bIsIncompleteInstall\":false", "\"bIsIncompleteInstall\":true", StringComparison.Ordinal)));
        Assert.Equal(0, EpicFiles.Manifest(item.Replace("1073741824", "\"1073741824\"", StringComparison.Ordinal))!.Size);
        Assert.Null(EpicFiles.Manifest("no"));
    }

    [Fact]
    public void Names_come_from_the_library_then_the_install()
    {
        static EpicInstall Install(string id, string? name = null) => new(id, $"ns:item:{id}", @"C:\Games\Folder Name\", "a.exe", name);
        Assert.Equal("Red Dead Redemption 2", EpicFiles.Name(Install("Heather", "x"), Titles));
        Assert.Equal("Old", EpicFiles.Name(Install("b", "Old"), Titles));
        Assert.Equal("Unreal Engine 5.8", EpicFiles.Name(Install("UE_5.8"), Titles));
        Assert.Equal("Folder Name", EpicFiles.Name(Install("c"), Titles));
        Assert.Equal(["a", "b"], EpicFiles.Titles("""{"items":[{"title":"A","appId":{"appName":"a"}},{"title":"x"},3,{"title":"B","appId":{"appName":"b"}}]}""").Keys);
        Assert.Empty(EpicFiles.Titles("""{"items":{}}"""));
    }

    [Fact]
    public void Newest_play_time_of_every_account_is_used()
    {
        var played = EpicFiles.LastPlayed("""{"one":{"k":"2026-12-01T10:00:00Z","bad":"x","n":5},"two":{"k":"2026-12-20T10:00:00.000Z"},"three":7}""");
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero), Assert.Single(played).Value);
        Assert.Empty(EpicFiles.LastPlayed("["));
    }

    [Fact]
    public void Only_what_finishes_after_the_start_is_announced_and_only_once()
    {
        var start = DateTimeOffset.FromUnixTimeMilliseconds(1_000_000);
        const string text = """{"acc":[{"key":"n:i:a","kind":"installed","at":999999},{"key":"n:i:b","kind":"installed","at":1000001},{"key":"n:i:c","kind":"updated","at":1000002.5},{"key":"n:i:d","kind":"removed","at":1000003},{"key":"n:i:e","kind":"installed","at":"x"},{"at":"x"},4]}""";
        var downloads = new EpicDownloads(start);
        Assert.Equal([("n:i:b", false), ("n:i:c", true)], downloads.New(EpicFiles.Finished(text)));
        Assert.Empty(downloads.New(EpicFiles.Finished(text)));
        Assert.Empty(EpicFiles.Finished("""{"acc":{}}"""));
    }

    [Theory]
    [InlineData("""{"version":1,"operations":[]}""", 0)]
    [InlineData("""{"operations":{}}""", 0)]
    [InlineData("""{"operations":[{"x":{"artifactId":"Heather"}},{"key":"n:i:Fortnite"}]}""", 2)]
    [InlineData("""{"operations":{"k":{"a":["Heather"]}}}""", 1)]
    [InlineData("half {", 0)]
    public void Queue_of_an_unknown_shape_is_still_counted(string text, int count)
    {
        var queue = EpicFiles.Queue(text);
        Assert.Equal(count, queue.Count);
        Assert.Equal(count > 0, queue.Words.Contains("Heather"));
        var content = EpicDownloads.Content(count, ["Red Dead Redemption 2"], null, null);
        Assert.Equal(count > 0, content is not null);
        Assert.Null(content?.Progress);
    }

    private const string Free = """
        {"data":{"Catalog":{"searchStore":{"elements":[
          {"title":"Mystery","id":"m","productSlug":"[]","promotions":{"promotionalOffers":[],"upcomingPromotionalOffers":[{"promotionalOffers":[{"startDate":"2026-12-31T16:00:00.000Z","endDate":"2027-01-07T16:00:00.000Z","discountSetting":{"discountPercentage":0}}]}]}},
          {"title":"The Survivalists","id":"s","productSlug":"the-survivalists-a43bfc","promotions":{"promotionalOffers":[{"promotionalOffers":[{"startDate":"2026-12-29T16:00:00.000Z","endDate":"2026-12-30T16:00:00.000Z","discountSetting":{"discountPercentage":0}}]}],"upcomingPromotionalOffers":[]}},
          {"title":"Only cheaper","id":"c","promotions":{"promotionalOffers":[{"promotionalOffers":[{"startDate":"2026-12-29T16:00:00.000Z","endDate":"2026-12-30T16:00:00.000Z","discountSetting":{"discountPercentage":50}}]}]}},
          {"title":"None","id":"n","promotions":null}, 7
        ]}}}}
        """;

    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.FromHours(3));
    private static readonly HashSet<string> Nothing = [];

    [Fact]
    public void Free_games_are_read_and_cheaper_ones_skipped()
    {
        var games = FreeGames.Parse(Free)!;
        Assert.Equal(["s", "m"], games.Select(g => g.Id));
        Assert.Equal("https://store.epicgames.com/p/the-survivalists-a43bfc", FreeGames.Link(games[0]));
        Assert.Equal("https://store.epicgames.com/free-games", FreeGames.Link(games[1]));
        Assert.Null(FreeGames.Parse("<html>"));
        Assert.Null(FreeGames.Parse("""{"data":{"Catalog":null}}"""));
        var page = FreeGames.Content(games, new HashSet<string> { "The Survivalists" }, Now)!;
        Assert.Equal(["s", "m"], page.Rows!.Select(r => r.Id));
        Assert.NotNull(page.Rows![0].Note);
        Assert.Null(page.Rows![1].Note);
        Assert.Equal(["m"], FreeGames.Content(games, Nothing, Now.AddDays(1))!.Rows!.Select(r => r.Id));
        Assert.Null(FreeGames.Content(games, Nothing, Now.AddDays(30)));
    }

    [Fact]
    public void A_giveaway_without_an_end_is_shown()
    {
        var game = FreeGames.Parse(Free)![0] with { Until = new DateTimeOffset(9999, 12, 31, 23, 59, 59, TimeSpan.Zero) };
        Assert.NotNull(FreeGames.Content([game], Nothing, Now)!.Rows![0].Text);
        Assert.Empty(FreeGames.Parse(Free.Replace("\"discountPercentage\":0", "\"discountPercentage\":\"0\"", StringComparison.Ordinal))!);
    }

    [Fact]
    public void Free_game_is_announced_once_and_not_if_owned()
    {
        var games = FreeGames.Parse(Free)!;
        var (notice, ids) = FreeGames.News(games, Nothing, Nothing, Now);
        Assert.Equal(["s"], ids);
        Assert.Equal("free:s", notice!.Actions!.Single().Id);
        Assert.Null(FreeGames.News(games, Nothing, new HashSet<string>(ids), Now).Notice);
        Assert.Null(FreeGames.News(games, new HashSet<string> { "The Survivalists" }, Nothing, Now).Notice);
        // Sıradaki oyun başlayınca o da bildirilir.
        Assert.Equal(["m"], FreeGames.News(games, Nothing, new HashSet<string>(ids), Now.AddDays(2)).Ids);
    }

    [Fact]
    public void Only_language_and_country_are_sent()
    {
        var source = FreeGames.Source("tr", "TR");
        Assert.Equal("store-site-backend-static.ak.epicgames.com", source.Host);
        Assert.Equal("?locale=tr&country=TR&allowCountries=TR", source.Query);
    }
}
