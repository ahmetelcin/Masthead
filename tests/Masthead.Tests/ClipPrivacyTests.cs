using System.Diagnostics;
using System.Text;
using Masthead.Core.Clipboard;
using Masthead.Core.State;
using Xunit.Abstractions;

namespace Masthead.Tests;

/// <summary>Örneklerin hepsi sahtedir; kaynakta bütün bir anahtar gibi durmasınlar diye çalışırken birleştirilirler.</summary>
public class ClipPrivacyTests(ITestOutputHelper output)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Tekrarlanabilir sahte rastgele yazı.</summary>
    private static string Fake(int length, string set = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789", int seed = 7)
    {
        var random = new Random(seed * 1000 + length);
        return new string([.. Enumerable.Range(0, length).Select(_ => set[random.Next(set.Length)])]);
    }

    private const string Hex = "0123456789abcdef", Upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static TheoryData<string, string> Secrets()
    {
        string random = Fake(30), jwt = "eyJ" + Fake(24) + ".eyJ" + Fake(60) + "." + Fake(43);
        return new()
        {
            { "private-key", "-----BEGIN " + "PRIVATE KEY-----\n" + Fake(64) },
            { "private-key", "-----BEGIN OPENSSH " + "PRIVATE KEY-----\n" + Fake(64) },
            { "private-key", "metin\n-----BEGIN PGP " + "PRIVATE KEY BLOCK-----" },
            { "private-key", "PuTTY-User-" + "Key-File-3: ssh-ed25519" },
            { "private-key", "AGE-SECRET-" + "KEY-1" + Fake(58, Upper) },
            { "jwt", jwt },
            { "jwt", "Authorization: Bearer " + jwt },
            { "otpauth", "otpauth://totp/Ornek:ali?secret=" + Fake(16, Upper) + "&issuer=Ornek" },
            { "otpauth", "otpauth-migration://offline?data=" + Fake(30) },
            { "url-password", "https://ali:" + Fake(12) + "@example.com/depo.git" },
            { "url-password", "postgres://app:" + Fake(16) + "@localhost:5432/veri" },
            { "url-password", "https://example.com/reset?user=1&token=" + Fake(32) },
            { "url-password", "https://example.com/a?api_key=" + Fake(20) },
            { "access-key", "sk-proj-" + Fake(48) },
            { "access-key", "ANTHROPIC_API_KEY=sk-ant-" + "api03-" + Fake(80) },
            { "access-key", "sk_live_" + Fake(24) },
            { "access-key", "sb_secret_" + Fake(22) + "_" + Fake(8) },
            { "access-key", "gsk_" + Fake(52) },
            { "access-key", "xai-" + Fake(80) },
            { "access-key", "NOTION=ntn_" + Fake(46) },
            { "access-key", "lin_api_" + Fake(40) },
            { "access-key", "pplx-" + Fake(48) },
            { "access-key", "vcp_" + Fake(56) },
            { "access-key", "re_" + Fake(8) + "_" + Fake(24) },
            { "access-key", "Authorization: Bearer 9" + Fake(30) },
            { "access-key", "-H 'authorization: Basic 1" + Fake(24) + "=='" },
            { "access-key", "ghp_" + random + ClipSecret.GitHubSum(random) },
            { "access-key", "gho_" + Fake(36) },
            { "access-key", "github_pat_" + Fake(22) + "_" + Fake(59) },
            { "access-key", "glpat-" + Fake(20) },
            { "access-key", "aws_access_key_id = AKIA" + Fake(16, Upper) },
            { "access-key", "AIza" + Fake(35) },
            { "access-key", "\"client_secret\": \"GOCSPX-" + Fake(28) + "\"" },
            { "access-key", "xoxb-" + Fake(12, "0123456789") + "-" + Fake(24) },
            { "access-key", "npm_" + Fake(36) },
            { "access-key", "hf_" + Fake(34) },
            { "access-key", "SG." + Fake(22) + "." + Fake(43) },
            { "access-key", "123456789:AA" + Fake(33) },
            { "access-key", "https://hooks.slack.com/services/T" + Fake(8, Upper) + "/B" + Fake(8, Upper) + "/" + Fake(24) },
            { "access-key", "AccountName=a;AccountKey=" + Fake(86) + "==" },
            { "card", "4111 1111 1111 1111" },
            { "card", "kart: 5555555555554444, son" },
            { "card", "3782-822463-10005" },
            { "card", "9792-0300-0000-0000" },
            { "iban", "TR33 0006 1005 1978 6457 8413 26" },
            { "iban", "IBAN: TR330006100519786457841326 Ali Veli" },
            { "iban", "GB82 WEST 1234 5698 7654 32" },
            { "iban", "de89370400440532013000" },
            { "identity", "10000000146" },
            { "identity", "TC: 10000000146, Ali" },
            { "suspect", "Masthead2026!" },
            { "suspect", "aB3$xK9mQ2z" },
            { "suspect", "P@ssw0rd123" },
            { "suspect", "kahve#Kupa77*" },
            { "suspect", Fake(20) },
            { "suspect", Fake(16, seed: 9) },
            { "suspect", Fake(43) + "=" },
            { "suspect", "ghp_" + random + "000000" }, // Sağlaması tutmayan: kesin değil, şüpheli.
        };
    }

    /// <summary>Günlük hayatta kopyalanan sıradan yazılar.</summary>
    private static readonly string[] Ordinary =
    [
        "https://example.com/watch?v=dQw4w9WgXcQ", "www.example.com/Sayfa1", "github.com/ahmet/Masthead2", "http://localhost:5000/api/v1/Items?id=5",
        "https://example.com/arama?q=password", "https://example.com/?token=<TOKEN>", "postgres://user:$PASS@localhost/db", "youtu.be/dQw4w9WgXcQ",
        "mailto:Ali.Veli2@example.com", "steam://run/108600", "Ali.Veli34@example.com", "destek+Kayit1@example.com.tr",
        @"C:\Users\Ali\Belgeler\Rapor2.pdf", @"C:/Windows/System32/drivers/etc", @"\\sunucu\Ortak1\dosya", "./src/Masthead.App/App.xaml.cs", "~/.config/App1/settings.json",
        "/usr/local/bin/Python3", "%APPDATA%\\Code1\\User", "$env:LOCALAPPDATA\\Masthead1", @"HKCU\Software\Valve\Steam1",
        "src/Masthead.App/App.xaml.cs:137", "Rapor_Son-2.pdf", "IMG_20261226_182000.jpg", "Ekran-Goruntusu-2026.png", "Masthead-Setup-1.0.0.exe",
        "6F9619FF-8B86-D011-B42D-00C04FC964FF", "{6F9619FF-8B86-D011-B42D-00C04FC964FF}", "6f9619ff-8b86-d011-b42d-00c04fc964ff",
        "9cb9ec1", "fc37ff4a01025d5069d57", "d41d8cd98f00b204e9800998ecf8427e", "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855",
        "sha256:e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", "00:1A:2B:3C:4D:5E", "0xDEADBEEF", "0x1210f88",
        "#FF8800", "#1A2B3C4D", "rgba(255,136,0,0.5)", "hsl(120,50%,40%)",
        "getUserById2", "MAX_SIZE_8K", "IslandStateMachine", "Masthead.Core.State.IslandSettings", "ClipHistory.MaxItems", "System.Text.Json.JsonSerializer",
        "Vector3.Normalize()", "GetClipboardSequenceNumber", "WM_CLIPBOARDUPDATE", "net10.0-windows10.0.19041.0", "font-size:12px;", "x=>x.Id==1", "items[0].Name",
        "Dictionary<string,Int32>", "List<ClipImage>", "</StackPanel>", "<TextBlock/>", "Float32Array", "--configuration=Release2", "@types/Node20", "Assert.Equal(1,Count);",
        "UTF8Encoding", "useEffect(()=>{},[])", "BUTTON_Primary1", "$ErrorActionPreference", "ERR_CONNECTION_REFUSED1", "0x80070005", "KB5031354", "CVE-2026-12345",
        "v1.2.3-Beta4", "10.0.12-rc.1", "2026-12-26T18:22:37Z", "2026-12-26T18:22:37.123+03:00", "26.12.2026", "18:22:37", "192.168.1.1", "192.168.1.1:8080",
        "1.250,00TL", "₺1.250,00", "1920x1080", "2560x1440@165Hz", "+90(532)4111111", "0532 411 11 11", "905324111111", "10000000145", "12345678901",
        "%80", "3.5GHz", "1234567812345670", "4111 1111 1111 1112", "TR33 0006 1005 1978 6457 8413 27", "TR-2026-000123", "Fatura-2026-Aralik", "A4_1241602",
        "Merhaba!", "Teşekkürler.", "\"Masthead\"", "(Ankara)", "İstanbul/Kadıköy", "#Masthead2026", "@ahmet_elcin1", "Windows11", "Ahmet&Mehmet",
        "Yarın 19:30'da maç var, geliyor musun?", "sk-learn ile ghp_ önekli jetonlar hakkında bir yazı", "npm_config_registry", "hf_hub_download", "re_export_all_modules", "gsk_params", "Authorization: Bearer <token>", "Authorization: Bearer YOUR_ACCESS_TOKEN",
        "eyJ ile başlayan yazı", "Şifremi unuttum, Reset2026! yazmadım", "Toplam: 4.111,00 TL (KDV dahil)", "git commit -m \"Fix bug 42\"", "dotnet test tests/Masthead.Tests -c Release",
        "BEGIN PUBLIC KEY", "-----BEGIN PUBLIC KEY-----", "Kaynak: https://example.com/a?b=C1 (26.12.2026)", "Ctrl+Alt+J", "AES-256-GCM", "RTX4070Ti", "SteelSeries:Arctis7",
    ];

    /// <summary>Uygulamadaki sırayla: önce kesin biçim, sonra şüpheli.</summary>
    private static string? Rule(string text) => ClipSecret.Find(text) ?? (ClipSuspect.IsIn(text) ? "suspect" : null);

    [Theory]
    [MemberData(nameof(Secrets))]
    public void Secrets_are_caught_by_their_rule(string rule, string text) => Assert.Equal(rule, Rule(text));

    [Fact]
    public void Ordinary_copies_are_rarely_caught()
    {
        Assert.True(Ordinary.Length >= 100 && Ordinary.Distinct().Count() == Ordinary.Length);
        // Kesin biçimler silinir, orada yanılma kabul edilmez.
        Assert.DoesNotContain(Ordinary, t => ClipSecret.Find(t) is not null);
        string[] wrong = [.. Ordinary.Where(ClipSuspect.IsIn)];
        output.WriteLine($"Yanlış yakalama: {wrong.Length}/{Ordinary.Length}: {string.Join("  ", wrong)}");
        Assert.True(wrong.Length <= Ordinary.Length * 3 / 100, string.Join("\n", wrong));
    }

    [Fact]
    public void GitHub_checksum_must_match()
    {
        string random = Fake(30, seed: 3), sum = ClipSecret.GitHubSum(random);
        Assert.Equal("access-key", ClipSecret.Find($"token=ghp_{random}{sum}"));
        Assert.Null(ClipSecret.Find($"ghp_{random}{(sum[0] == '0' ? '1' : '0')}{sum[1..]}"));
        // Uzunluğu değişen yeni biçimde öneke güvenilir.
        Assert.Equal("access-key", ClipSecret.Find("ghp_" + Fake(50)));
    }

    [Fact]
    public void Long_text_is_checked_quickly()
    {
        var watch = Stopwatch.StartNew();
        foreach (string part in new[] { "eyJ", "1111 ", "4111-", "sk-a ", "eyJaaaaaaaaaaa.", "-----BEGIN ", "a", "a://", "a:", "?token=", "TR33", "TR33 ", "12345678901 ", "SG.aaaaaaaaaaaa" })
        {
            string text = string.Concat(Enumerable.Repeat(part, ClipHistory.MaxTextLength / part.Length));
            ClipSecret.Find(text);
            ClipSuspect.IsIn(text);
        }
        Assert.True(watch.ElapsedMilliseconds < 5000, $"{watch.ElapsedMilliseconds} ms");
    }

    private static ClipHistory With(params (string Text, bool Suspect)[] copies)
    {
        var history = new ClipHistory();
        foreach (var (text, suspect) in copies)
            history.Add(text, Now, suspect);
        return history;
    }

    [Fact]
    public void Old_copies_expire_but_pinned_ones_stay()
    {
        var history = With(("sabit", false), ("eski", false));
        history.Add("yeni", Now.AddMinutes(50));
        history.TogglePin(1);
        var hour = TimeSpan.FromHours(1);
        Assert.Equal(Now + hour, history.NextEnd(hour));
        Assert.False(history.Expire(Now.AddMinutes(59), hour));
        Assert.True(history.Expire(Now.AddMinutes(61), hour));
        Assert.Equal(["sabit", "yeni"], history.Items.Select(c => c.Text));
        Assert.False(history.Expire(Now.AddYears(1), null));
        Assert.Null(history.NextEnd(null));
    }

    [Fact]
    public void Suspect_is_masked_and_leaves_after_thirty_seconds_unless_kept()
    {
        var history = With(("Gizli-Yazi1!", true), ("Tutulan-Yazi1!", true));
        history.Keep(2);
        foreach (var clip in history.Items)
        {
            string shown = $"{ClipContent.List([clip], null, Now)} {string.Join(' ', ClipContent.List([clip], null, Now).Rows!)} {ClipContent.Detail(clip, false)}";
            Assert.Equal(!clip.Suspect, shown.Contains(clip.Text!, StringComparison.Ordinal));
        }
        Assert.Equal(Now.AddSeconds(30), history.NextEnd(null));
        Assert.False(history.Expire(Now.AddSeconds(29), null));
        Assert.True(history.Expire(Now.AddSeconds(30), null));
        Assert.Equal("Tutulan-Yazi1!", Assert.Single(history.Items).Text);
    }

    [Fact]
    public void Emptied_clipboard_removes_the_last_copy()
    {
        var history = With(("önceki", false), ("son", false));
        Assert.True(history.Cleared(Now.AddSeconds(119)));
        Assert.False(history.Cleared(Now.AddSeconds(119)));
        Assert.Equal("önceki", Assert.Single(history.Items).Text);

        history = With(("geç", false));
        Assert.False(history.Cleared(Now.AddSeconds(121)));

        // Arada geçmişe girmeyen bir şey kopyalandıysa boşaltılan odur.
        history = With(("önceki", false));
        history.Leave();
        Assert.False(history.Cleared(Now));

        history = With(("sabit", false));
        history.TogglePin(1);
        Assert.False(history.Cleared(Now));
        history.ClearAll();
        Assert.Empty(history.Items);
    }

    [Fact]
    public void Choices_are_saved()
    {
        var clips = new ClipSettings(false, ClipKeep.UntilClosed) { MaskSuspects = false, ClearOnLock = true, Programs = ["Signal"] };
        var saved = IslandSettings.Parse((IslandSettings.Empty with { Clips = clips }).Serialize())!.Clips;
        Assert.Equal((false, ClipKeep.UntilClosed, false, true, "Signal"), (saved.SkipSecrets, saved.Keep, saved.MaskSuspects, saved.ClearOnLock, Assert.Single(saved.Programs)));
        Assert.Null(saved.Lifetime);
        var first = IslandSettings.Parse("{}")!.Clips;
        Assert.Equal((true, true, false, TimeSpan.FromHours(1)), (first.SkipSecrets, first.MaskSuspects, first.ClearOnLock, first.Lifetime));
        Assert.Same(ClipSource.DefaultPrograms, first.Programs);
        // Hepsini çıkaran kullanıcıya hazır liste geri gelmez.
        Assert.Empty(IslandSettings.Parse((IslandSettings.Empty with { Clips = first with { Programs = [] } }).Serialize())!.Clips.Programs);
    }
}
