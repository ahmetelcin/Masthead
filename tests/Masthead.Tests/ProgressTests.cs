using Masthead.Core.Content;
using Masthead.Progress;
using Masthead.Steam;
using Masthead.Taskbar;

namespace Masthead.Tests;

public class ProgressTests
{
    private const long GB = 1L << 30;

    private static string Manifest(long total, long done, long stage = 0, long staged = 0) => $$"""
        "AppState"
        {
        	"appid"		"740"
        	"name"		"Oyun \"İki\""
        	"BytesToDownload"		"{{total}}"
        	"BytesDownloaded"		"{{done}}"
        	"BytesToStage"		"{{stage}}"
        	"BytesStaged"		"{{staged}}"
        }
        """;

    [Fact]
    public void Steam_manifest_gives_name_and_progress()
    {
        var item = SteamManifest.Parse(Manifest(4 * GB, GB))!.ToItem(740, default);
        Assert.Equal(("steam-740", "Oyun \"İki\"", 0.25), (item.Id, item.Name, item.Progress));
        Assert.StartsWith("1", item.Note, StringComparison.Ordinal);
        // Dosya başlangıçtan beri yenilenmediyse yüzde uydurulmaz.
        var stale = SteamManifest.Parse(Manifest(0, 0))!.ToItem(740, new(0, 159L << 20));
        Assert.Equal((null, "159 MB iniyor"), (stale.Progress, stale.Note));
        Assert.Null(SteamManifest.Parse(Manifest(4 * GB, GB))!.ToItem(740, new(GB, 4 * GB)).Progress);
        Assert.Equal(0.1, SteamManifest.Parse(Manifest(0, 0, 100, 10))!.ToItem(740, default).Progress);
        Assert.Null(SteamManifest.Parse(Manifest(0, 0))!.ToItem(740, default).Progress);
        Assert.Null(SteamManifest.Parse("bozuk"));
        Assert.Equal([@"C:\Steam", @"D:\Oyunlar"], SteamManifest.Libraries("\"path\"\t\"C:\\\\Steam\"\n\"path\"\t\"D:\\\\Oyunlar\""));
    }

    [Fact]
    public void Steam_log_tells_running_from_paused()
    {
        var log = new SteamLog();
        log.Read("[2026-12-25 21:53:43] AppID 740 state changed : Update Required,Fully Installed,Update Queued,Update Running,");
        log.Read("[2026-12-25 21:53:54] AppID 740 update started : download 5/125153488, store 0/0, reuse 0/126993691");
        log.Read("[2026-12-25 21:53:54] AppID 740 state changed : Update Required,Update Queued,Update Running,Update Started,\r");
        log.Read("[2026-12-25 21:53:55] AppID 9 state changed : Update Required,Fully Installed,Update Paused,");
        log.Read("anlamsız AppID x");
        Assert.Equal([new(740, new SteamStart(5, 125153488))], log.Active);
        log.Read("[2026-12-25 21:54:13] AppID 740 state changed : Update Required,Fully Installed,Update Paused,Prefetching Info,");
        Assert.Empty(log.Active);
    }

    [Theory]
    [InlineData("Unreal Editor - 1 çalışan pencere", "Unreal Editor")]
    [InlineData("A - B - 12 running windows", "A - B")]
    [InlineData("Dosya Gezgini", "Dosya Gezgini")]
    public void Taskbar_label_loses_its_window_count(string label, string name) => Assert.Equal(name, TaskbarText.Name(label));

    [Fact]
    public void Taskbar_id_gives_the_program()
    {
        var folder = Guid.Parse("6D809377-6AF0-444B-8957-A3773F02200E");
        Assert.Equal((folder, @"Blender\blender.exe"), TaskbarText.Program(@"Appid: {6D809377-6AF0-444B-8957-A3773F02200E}\Blender\blender.exe"));
        Assert.Equal((null, @"D:\UE\UnrealEditor.exe"), TaskbarText.Program(@"Appid: D:\UE\UnrealEditor.exe"));
        Assert.Null(TaskbarText.Program("Appid: Microsoft.WindowsTerminal_8wekyb3d8bbwe!App"));
        Assert.Null(TaskbarText.Program(""));
    }

    private static string Many(int count) => $"{count} iş";

    [Fact]
    public void One_job_fills_the_page_and_many_become_rows()
    {
        Assert.Null(ProgressItem.Build([], Many));
        var one = ProgressItem.Build([new("a", "Oyun", 0.427, "not")], Many)!;
        Assert.Equal(("Oyun", "%42 · not", 0.42), (one.Title, one.Text, one.Progress));
        Assert.Null(one.Rows);
        var two = ProgressItem.Build([new("a", "Oyun", 0.5), new("b", "Unreal", null)], Many)!;
        Assert.Equal(("2 iş", 0.5), (two.Title, two.Progress));
        Assert.Equal(["%50", ""], two.Rows!.Select(r => r.Text));
        Assert.NotNull(ContentRules.Normalize(two));
    }
}
