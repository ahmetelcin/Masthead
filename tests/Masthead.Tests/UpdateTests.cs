using Masthead.App.Updates;
using Masthead.Core.State;
using Masthead.Core.Updates;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace Masthead.Tests;

public sealed class UpdateTests : IDisposable
{
    private readonly string _exe = Path.GetTempFileName();
    private readonly Ed25519PrivateKeyParameters _key = new(new SecureRandom());

    public UpdateTests() => File.WriteAllText(_exe, "yeni sürüm");

    public void Dispose() => File.Delete(_exe);

    private static string PublicOf(Ed25519PrivateKeyParameters key) => Convert.ToBase64String(key.GeneratePublicKey().GetEncoded());

    private static string Sign(Ed25519PrivateKeyParameters key, byte[] message)
    {
        var signer = new Ed25519Signer();
        signer.Init(true, key);
        signer.BlockUpdate(message, 0, message.Length);
        return Convert.ToBase64String(signer.GenerateSignature());
    }

    [Fact]
    public void Signed_file_is_accepted()
    {
        string hash = UpdateSignature.HashFile(_exe);
        Assert.Equal(UpdateCheck.Valid, UpdateSignature.Verify(_exe, $"{hash}  Masthead.exe\n", Sign(_key, UpdateSignature.MessageFor(hash)) + "\n", PublicOf(_key)));
    }

    [Fact]
    public void Changed_file_is_refused_even_with_a_matching_hash()
    {
        string signature = Sign(_key, UpdateSignature.MessageFor(UpdateSignature.HashFile(_exe)));
        string oldHash = UpdateSignature.HashFile(_exe);
        File.AppendAllText(_exe, "!");
        Assert.Equal(UpdateCheck.WrongHash, UpdateSignature.Verify(_exe, oldHash, signature, PublicOf(_key)));
        // Sunucuyu ele geçiren, özeti de değiştirir; imzayı üretemez.
        Assert.Equal(UpdateCheck.BadSignature, UpdateSignature.Verify(_exe, UpdateSignature.HashFile(_exe), signature, PublicOf(_key)));
    }

    [Fact]
    public void Other_key_other_purpose_and_broken_values_are_refused()
    {
        string hash = UpdateSignature.HashFile(_exe), good = Sign(_key, UpdateSignature.MessageFor(hash));
        Assert.Equal(UpdateCheck.BadSignature, UpdateSignature.Verify(_exe, hash, Sign(new(new SecureRandom()), UpdateSignature.MessageFor(hash)), PublicOf(_key)));
        Assert.Equal(UpdateCheck.BadSignature, UpdateSignature.Verify(_exe, hash, Sign(_key, System.Text.Encoding.UTF8.GetBytes("nimbus-update-v1\n" + hash)), PublicOf(_key)));
        foreach (string signature in new[] { "", "??", "AAAA", good[..^8] })
            Assert.Equal(UpdateCheck.BadSignature, UpdateSignature.Verify(_exe, hash, signature, PublicOf(_key)));
        Assert.Equal(UpdateCheck.BadSignature, UpdateSignature.Verify(_exe, hash, good, ""));
        Assert.Equal(UpdateCheck.WrongHash, UpdateSignature.Verify(_exe, "", good, PublicOf(_key)));
    }

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("1.2", "1.2.0")]
    [InlineData("v1.2.3/../../x", null)]
    [InlineData("v1.2.3-beta", null)]
    [InlineData("v1.2.3\n", null)]
    [InlineData("v١.٢", null)]
    [InlineData("99999999999.1", null)]
    [InlineData("", null)]
    public void Only_a_version_is_a_tag(string tag, string? version) => Assert.Equal(version, UpdateRules.ParseTag(tag)?.Version.ToString());

    [Theory]
    [InlineData("""{"tag_name":"v1.1.0"}""", "v1.1.0")]
    [InlineData("""{"tag_name":5}""", null)]
    [InlineData("""{"message":"Not Found"}""", null)]
    [InlineData("[]", null)]
    [InlineData("<html>", null)]
    public void Reads_the_latest_release(string json, string? tag) => Assert.Equal(tag, UpdateRules.ParseLatest(json)?.Tag);

    [Fact]
    public void Older_or_relabelled_program_is_refused()
    {
        Version old = new(1, 0, 0), now = new(1, 1, 0), next = new(1, 2, 0);
        Assert.True(UpdateRules.Fits(next, next, now));
        Assert.False(UpdateRules.Fits(old, next, now));
        Assert.False(UpdateRules.Fits(old, old, now));
        Assert.False(UpdateRules.Fits(now, now, now));
        Assert.Equal(next, UpdateRules.ParseProduct("1.2.0+13056c9"));
        Assert.Equal(next, UpdateRules.ParseProduct("1.2.0        "));
        Assert.Equal(new Version(0, 0, 0), UpdateRules.ParseProduct(null));
    }

    [Fact]
    public void Asks_once_a_day_and_at_once_for_a_newer_one()
    {
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        Assert.False(new UpdateState().ShouldAsk(now));
        var asked = UpdateState.Parse(new UpdateState(now, "v1.1.0", "v1.1.0", now).Serialize());
        Assert.False(asked.ShouldAsk(now.AddHours(23)));
        Assert.True(asked.ShouldAsk(now.AddHours(24)));
        Assert.True((asked with { Tag = "v1.2.0" }).ShouldAsk(now.AddHours(1)));
        Assert.True(UpdateRules.IsDue(now, UpdateRules.CheckEvery, now.AddDays(-3))); // Saat geri alınmış.
        // Yanıt birkaç saniye geç yazılsa da üçüncü adımda bakılır, ikincide bakılmaz.
        var answered = now.AddSeconds(5);
        Assert.False(UpdateRules.IsDue(answered, UpdateRules.CheckEvery, now + 2 * UpdateRules.Tick));
        Assert.True(UpdateRules.IsDue(answered, UpdateRules.CheckEvery, now + 3 * UpdateRules.Tick));
        Assert.Equal(new UpdateState(), UpdateState.Parse("bozuk"));
    }

    [Fact]
    public void Later_hides_the_update_for_a_day_and_a_failed_install_waits()
    {
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        var state = UpdateState.Parse((new UpdateState(now, "v1.1.0") { Postponed = now, TriedTag = "v1.1.0", Tried = now }).Serialize());
        Assert.True(state.IsPostponed(now.AddHours(23)));
        Assert.False(state.ShouldAsk(now.AddHours(23)));
        Assert.False((state with { Tag = "v1.2.0" }).ShouldAsk(now.AddHours(23)));
        Assert.True(state.ShouldAsk(now.AddHours(24)));
        Assert.False(new UpdateState().IsPostponed(now));
        Assert.False(state.MayInstall(now.AddHours(23)));
        Assert.True(state.MayInstall(now.AddHours(24)));
        Assert.True((state with { Tag = "v1.2.0" }).MayInstall(now));
        Assert.False(IslandSettings.Parse((IslandSettings.Empty with { UpdateAlerts = false }).Serialize())!.UpdateAlerts);
        Assert.True(IslandSettings.Parse("{}")!.UpdateAlerts);
    }

    [Fact]
    public void News_travel_in_the_release_text()
    {
        var own = new Version(3, 2, 1);
        string news = """{"version":"3.2.1","texts":{"en":{"title":"Big\nnews","items":[{"glyph":"X","title":"One","text":"a > b"},{"text":"no title"},null]}}}""";
        string json = System.Text.Json.JsonSerializer.Serialize(new { tag_name = "v3.2.1", body = $"## New\n\n- x\n\n<!-- news\n{news}\n-->\n" });
        var release = UpdateRules.ParseLatest(json)!;
        var read = Assert.Single(ReleaseNews.Parse(UpdateState.Parse(new UpdateState { News = release.News }.Serialize()).News, own));
        Assert.Equal(("Big news", new NewsItem("X", "One", "a > b")), (read.Title, Assert.Single(read.Items)));
        Assert.Empty(ReleaseNews.Parse(release.News, new(3, 2, 2)));
        foreach (string? body in new[] { null, "", "<!-- news -->", "<!-- news {] } -->", "<!-- news {\"version\":\"3.2.1\"} -->" })
            Assert.Empty(ReleaseNews.Parse(ReleaseNews.Find(body), own));
    }

    [Fact]
    public void News_of_skipped_versions_are_shown_too()
    {
        static string One(string version, string more = "") => $$$"""{"version":"{{{version}}}","texts":{"en":{"title":"T{{{version}}}","items":[{"title":"One"}]}}{{{more}}}}""";
        string news = One("1.0.6", $""","older":[{One("1.0.4")},{One("1.0.5")},null,{One("1.0.5")},{One("1.0.9")},{"{}"}]""");
        string[] Shown(Version? after) => [.. ReleaseNews.Parse(news, new(1, 0, 6), after).Select(n => n.Title)];
        Assert.Equal(["T1.0.6", "T1.0.5", "T1.0.4"], Shown(new(1, 0, 3)));
        Assert.Equal(["T1.0.6"], Shown(new(1, 0, 5)));
        Assert.Equal(["T1.0.6", "T1.0.5", "T1.0.4"], Shown(null));
        Assert.Empty(ReleaseNews.Parse(news, new(1, 0, 5)));
    }

    /// <summary>Sürüm yükseltilirken yenilikler unutulmasın.</summary>
    [Fact]
    public void Own_news_match_the_version_and_every_language()
    {
        string project = File.ReadAllText(Path.Combine(Root(), "src", "Masthead.App", "Masthead.App.csproj"));
        var version = Version.Parse(System.Text.RegularExpressions.Regex.Match(project, "<Version>(.+?)</Version>").Groups[1].Value);
        Assert.NotEmpty(ReleaseNews.Parse(ReleaseNews.Own, version));
        using var doc = System.Text.Json.JsonDocument.Parse(ReleaseNews.Own);
        var texts = doc.RootElement.GetProperty("texts");
        Assert.Single(Masthead.Core.Languages.Language.All.Select(l => texts.GetProperty(l.Code).GetProperty("items").GetArrayLength()).Distinct());
    }

    private static string Root()
    {
        string folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "src", "Masthead.App")))
            folder = Path.GetDirectoryName(folder)!;
        return folder;
    }

    [Fact]
    public void Installed_version_is_told_once()
    {
        var state = new UpdateState { TriedTag = "v1.0.4" };
        Assert.True(state.ShouldTell(new(1, 0, 4)));
        Assert.False(state.ShouldTell(new(1, 0, 3))); // Kurulum yarıda kalmış.
        Assert.False((state with { ToldTag = "v1.0.4" }).ShouldTell(new(1, 0, 4)));
        Assert.False(new UpdateState().ShouldTell(new(1, 0, 4)));
    }

    [Fact]
    public void Mode_is_kept_in_the_settings()
    {
        var saved = IslandSettings.Empty with { Updates = UpdateMode.Automatic };
        Assert.Equal(UpdateMode.Automatic, IslandSettings.Parse(saved.Serialize())!.Updates);
        Assert.Equal(UpdateMode.Ask, IslandSettings.Parse("{}")!.Updates);
    }
}
