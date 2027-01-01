using System.Buffers.Binary;
using System.Text;
using Masthead.Core.Content;
using Masthead.Core.Modules;
using Masthead.Performance;

namespace Masthead.Tests;

public class PerformancePluginTests
{
    private const uint Total = uint.MaxValue;
    private const int EntrySize = 1324, GpuSize = 1304;

    private sealed record Fake(uint Source, float Value, uint Gpu = 0, string Unit = "", string Name = "x");

    private static byte[] Memory(IReadOnlyList<Fake> entries, string[]? gpus = null, uint signature = MahmReader.Signature, int entrySize = EntrySize, long time = 1000)
    {
        gpus ??= ["Test GPU"];
        var data = new byte[32 + entries.Count * entrySize + gpus.Length * GpuSize];
        void Write(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
        Write(0, signature);
        Write(4, 0x00020000);
        Write(8, 32);
        Write(12, (uint)entries.Count);
        Write(16, (uint)entrySize);
        Write(20, (uint)time);
        Write(24, (uint)gpus.Length);
        Write(28, GpuSize);
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            int at = 32 + i * entrySize;
            Encoding.Latin1.GetBytes(e.Name).CopyTo(data, at);
            Encoding.Latin1.GetBytes(e.Unit).CopyTo(data, at + 260);
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at + 1300), e.Value);
            Write(at + 1316, e.Gpu);
            Write(at + 1320, e.Source);
        }
        for (int i = 0; i < gpus.Length; i++)
            Encoding.Latin1.GetBytes(gpus[i]).CopyTo(data, 32 + entries.Count * entrySize + i * GpuSize + 520);
        return data;
    }

    private static readonly Fake[] Game =
    [
        new(0x00, 67, 0, "°C"), new(0x30, 98, 0, "%"), new(0x30, 3, 1, "%"), new(0x61, 115.4f, 0, "W"), new(0x61, 20, 1, "W"),
        new(0x20, 1980, 0, "MHz"), new(0x22, 8000, 0, "MHz"), new(0x31, 5324.8f, 0, "MB"), new(0x31, 500, 1, "MB"), new(0x10, 45, 0, "%"), new(0x11, 2100, 0, "RPM"),
        new(0x80, 60, 0, "°C"), new(0x80, 74, Total, "°C"), new(0x90, 31.4f, Total, "%"), new(0x100, 44.2f, Total, "W"), new(0xA0, 4729, Total, "MHz"),
        new(0x91, 18329, 0, "MB"), new(0x50, 143.4f, Total), new(0x51, 6.94f, Total, "ms"), new(0x55, 98, Total), new(0x56, 72, Total), new(0x53, 130, Total),
    ];

    private static PerformanceReadings Read(IReadOnlyList<Fake> entries, int? previous = null, string[]? gpus = null) =>
        PerformanceReadings.From(MahmReader.Parse(Memory(entries, gpus))!, previous);

    private static bool All(string id) => true;

    [Fact]
    public void Values_are_found_by_source_id_and_gpu()
    {
        var r = Read(Game, gpus: ["NVIDIA GeForce RTX 4070", "Intel UHD"]);
        Assert.Equal((0, "NVIDIA GeForce RTX 4070"), (r.Gpu, r.GpuName));
        Assert.Equal((67f, 98f, 115.4f, 1980f, 8000f, 45f, 2100f), (r.GpuTemperature, r.GpuUsage, r.GpuPower, r.GpuClock, r.MemoryClock, r.FanPercent, r.FanSpeed));
        Assert.Equal((74f, 31.4f, 44.2f, 4729f), (r.CpuTemperature, r.CpuUsage, r.CpuPower, r.CpuClock));
        Assert.Equal((5324.8f, 18329f), (r.VideoMemory, r.Ram));
        Assert.Equal((143.4f, 6.94f, 98f, 72f, 130f), (r.Fps, r.FrameTime, r.Low1, r.Low01, r.AverageFps));
    }

    [Fact]
    public void No_data_values_are_left_out()
    {
        var r = Read([new(0x50, float.MaxValue, Total), new(0x55, float.MaxValue, Total), new(0x51, 0, Total), new(0x00, float.NaN)]);
        Assert.Equal((null, null, null, null), (r.Fps, r.Low1, r.FrameTime, r.GpuTemperature));
        Assert.True(r.HasFps);
        Assert.False(Read([new(0x00, 50)]).HasFps);
    }

    [Theory]
    [InlineData(100f, "50 → 100")]
    [InlineData(52f, "50")]
    [InlineData(null, "50")]
    public void Generated_frames_are_written_next_to_the_games_own(float? scaled, string expected)
    {
        var r = new PerformanceReadings().WithFrames(new(50, 20, 50, null, null), scaled: scaled).FilledFrom(Read(Game));
        Assert.Equal(expected, Assert.Single(PerformanceContent.Overlay(r, id => id == "fps")).Text);
        Assert.Null(r.WithFrames(null).ShownFps);
    }

    [Fact]
    public void Cpu_totals_are_made_from_cores_when_missing()
    {
        var r = Read([new(0x80, 60, 0), new(0x80, 72, 1), new(0x90, 20, 0), new(0x90, 40, 1), new(0xA0, 3000, 0), new(0xA0, 4500, 1)]);
        Assert.Equal((72f, 30f, 4500f), (r.CpuTemperature, r.CpuUsage, r.CpuClock));
    }

    [Fact]
    public void Fahrenheit_is_converted()
    {
        Assert.Equal(100f, Read([new(0x80, 212, Total, "°F")]).CpuTemperature);
    }

    [Theory]
    [InlineData(2f, 2f, null, 0)]   // boşta sıcaklığı olan kart
    [InlineData(5f, 90f, null, 1)]
    [InlineData(5f, 90f, 0, 1)]
    [InlineData(40f, 50f, 0, 0)]    // küçük fark kartı değiştirmez
    [InlineData(40f, 50f, 1, 1)]
    public void Active_gpu_is_the_busy_one(float first, float second, int? previous, int expected)
    {
        Assert.Equal(expected, Read([new(0x00, 50, 0), new(0x30, first, 0), new(0x30, second, 1)], previous, ["a", "b"]).Gpu);
    }

    [Theory]
    [InlineData(0xDEADu)]
    [InlineData(0u)]
    public void Dead_or_foreign_memory_is_ignored(uint signature)
    {
        Assert.Null(MahmReader.Parse(Memory(Game, signature: signature)));
    }

    [Fact]
    public void Broken_headers_never_read_outside()
    {
        Assert.Null(MahmReader.Parse([]));
        Assert.Null(MahmReader.Parse(new byte[31]));
        Assert.Null(MahmReader.Parse(Memory(Game, entrySize: 1300)));
        // Sayı veriden büyük: sığanlar okunur.
        var data = Memory(Game);
        Assert.Equal(3, MahmReader.Parse(data.AsSpan(0, 32 + 3 * EntrySize + 100))!.Entries.Count);
        foreach (int at in new[] { 8, 12, 16, 24, 28 })
        {
            var broken = (byte[])data.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(at), uint.MaxValue);
            _ = MahmReader.Parse(broken);
        }
    }

    [Fact]
    public void Bigger_entries_are_read_by_their_own_size()
    {
        Assert.Equal(67f, PerformanceReadings.From(MahmReader.Parse(Memory(Game, entrySize: 1400))!, null).GpuTemperature);
    }

    [Fact]
    public void Old_data_counts_as_closed()
    {
        var snapshot = MahmReader.Parse(Memory(Game, time: 1000))!;
        Assert.False(snapshot.IsStale(DateTimeOffset.FromUnixTimeSeconds(1030)));
        Assert.True(snapshot.IsStale(DateTimeOffset.FromUnixTimeSeconds(1200)));
    }

    [Fact]
    public void Overlay_rows_fit_the_limits()
    {
        var rows = PerformanceContent.Overlay(Read(Game), All);
        Assert.Equal(["fps", "lows", "frametime", "gpu", "vram", "cpu", "ram"], rows.Select(r => r.Id));
        Assert.Equal(["143  ort 130", "98  %0,1: 72", "6,9 ms", "67 °C  %98  115 W  1980 MHz  fan %45", "5,2 GB", "74 °C  %31  44 W  4729 MHz", "17,9 GB"], rows.Select(r => r.Text));
        Assert.True(rows.Count <= ContentRules.MaxRows);
        Assert.All(rows, r => Assert.True(r.Text.Length <= ContentRules.MaxRowText && r.Label.Length <= ContentRules.MaxLabel, r.Text));
    }

    [Fact]
    public void Extreme_values_still_fit()
    {
        var rows = PerformanceContent.Overlay(Read([new(0x00, 105), new(0x30, 100), new(0x61, 600), new(0x20, 3200), new(0x10, 100),
            new(0x50, 1e9f, Total), new(0x53, 1e9f, Total), new(0x55, 1e9f, Total), new(0x56, 1e9f, Total)]), All);
        Assert.All(rows, r => Assert.True(r.Text.Length <= ContentRules.MaxRowText, r.Text));
    }

    [Fact]
    public void Switches_hide_parts_and_rows()
    {
        var rows = PerformanceContent.Overlay(Read(Game), id => id is "gpu-temp" or "cpu-usage" or "lows");
        Assert.Equal([("lows", "98  %0,1: 72"), ("gpu", "67 °C"), ("cpu", "%31")], rows.Select(r => (r.Id, r.Text)));
        Assert.Empty(PerformanceContent.Overlay(Read(Game), _ => false));
    }

    [Fact]
    public void Frame_rate_rows_stay_on_desktop_and_say_no_data()
    {
        var r = Read([new(0x50, float.MaxValue, Total), new(0x55, float.MaxValue, Total), new(0x51, 0, Total)]);
        Assert.Equal("veri yok", Assert.Single(PerformanceContent.Page(r, All).Rows!).Text);
        // Oyun üstünde boş satır gösterilmez.
        Assert.Empty(PerformanceContent.Overlay(r, All));
    }

    [Fact]
    public void Page_shows_rows_with_bars_and_cpu_fact()
    {
        var c = PerformanceContent.Page(Read(Game, gpus: ["NVIDIA GeForce RTX 4070 Laptop GPU"]), All);
        Assert.Equal((PerformanceContent.ContentId, true), (c.Id, c.PanelOnly));
        Assert.Equal("NVIDIA GeForce RTX 4070 Laptop GPU", c.Text);
        Assert.Equal(0.98, c.Rows!.Single(r => r.Id == "gpu").Value!.Value, 2);
        var memory = c.Rows!.Single(r => r.Id == "vram");
        Assert.Equal(("5,2 GB", "8000 MHz"), (memory.Text, memory.Note));
        // Dar karta ikiden çok değer sığmaz; kalanlar küçük yazılır.
        Assert.All(c.Rows!, r => Assert.True(r.Text.Split("  ").Length <= 2, r.Text));
        Assert.Equal((ClosedSlot.Cpu, "74°"), (Assert.Single(c.Facts!).Slot, c.Facts![0].Text));
        Assert.Null(PerformanceContent.Page(Read(Game), id => id != "cpu-temp").Facts);
        Assert.True(c.Rows!.Count <= ContentRules.MaxRows);
    }

    [Fact]
    public void Page_says_when_nothing_can_be_read()
    {
        var c = PerformanceContent.Page(null, All);
        Assert.Null(c.Rows);
        Assert.Equal("Değerler okunamadı.", c.Text);
        Assert.False(PerformanceContent.Same(c, PerformanceContent.Page(Read(Game), All)));
        Assert.True(PerformanceContent.Same(PerformanceContent.Page(Read(Game), All), PerformanceContent.Page(Read(Game), All)));
    }

    [Fact]
    public void Page_offers_the_frame_permission_only_when_it_helps()
    {
        var r = Read([new(0x90, 20, Total)]);
        var ask = PerformanceContent.Page(r, All, FrameAccess.Ask);
        Assert.Equal(PerformanceContent.AllowAction, Assert.Single(ask.Actions!).Id);
        Assert.False(PerformanceContent.Same(ask, PerformanceContent.Page(r, All)));
        Assert.Null(PerformanceContent.Page(r, id => id != "fps", FrameAccess.Ask).Actions);
        var wait = PerformanceContent.Page(r, All, FrameAccess.SignOut);
        Assert.Null(wait.Actions);
        Assert.Contains("oturum", wait.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_values_come_from_the_other_source()
    {
        var other = Read(Game, gpus: ["Kart"]);
        var own = new PerformanceReadings { GpuName = "kart", GpuTemperature = 50, CpuUsage = 10 }.FilledFrom(other);
        Assert.Equal((50f, 98f, 10f, 74f, true), (own.GpuTemperature, own.GpuUsage, own.CpuUsage, own.CpuTemperature, own.HasFps));
        // Başka bir kartın değerleri bu karta yazılmaz.
        var foreign = new PerformanceReadings { GpuName = "Başka", GpuTemperature = 50 }.FilledFrom(other);
        Assert.Equal((50f, null, 74f), (foreign.GpuTemperature, foreign.GpuUsage, foreign.CpuTemperature));
        // Kare hızının değerleri karışmaz.
        var frames = new PerformanceReadings().WithFrames(new(200, 5, 190, null, null)).FilledFrom(other);
        Assert.Equal((200f, 190f, null), (frames.Fps, frames.AverageFps, frames.Low1));
        Assert.Equal(98, new PerformanceReadings().FilledFrom(other).Low1);
    }

    private const long Clock = 10_000_000;

    private static FrameStats Frames(params IEnumerable<double> times)
    {
        var stats = new FrameStats(Clock);
        double at = 1000;
        stats.Add((long)(at * Clock / 1000));
        foreach (double time in times)
            stats.Add((long)((at += time) * Clock / 1000));
        return stats;
    }

    [Fact]
    public void Frame_rate_is_that_of_the_last_second()
    {
        var rates = Frames(Enumerable.Repeat(20.0, 500).Concat(Enumerable.Repeat(5.0, 1000))).Read()!;
        Assert.Equal((200, 5), (rates.Fps, rates.FrameTime), new Near());
        Assert.Equal(100, rates.Average, 0.5f); // 1500 kare, 15 saniye
        Assert.Null(Frames().Read());
        Assert.Null(new FrameStats(Clock).Newest);
    }

    private sealed class Near : IEqualityComparer<(float, float)>
    {
        public bool Equals((float, float) a, (float, float) b) => Math.Abs(a.Item1 - b.Item1) < 0.5 && Math.Abs(a.Item2 - b.Item2) < 0.05;
        public int GetHashCode((float, float) value) => 0;
    }

    [Fact]
    public void Frames_drawn_in_the_background_change_only_the_current_rate()
    {
        var stats = new FrameStats(Clock);
        long at = Clock;
        void Draw(int count, double time, bool counts)
        {
            for (int i = 0; i < count; i++)
                stats.Add(at += (long)(time * Clock / 1000), counts);
        }
        Draw(6000, 5, true);
        var before = stats.Read()!;
        Draw(300, 32, false);
        var away = stats.Read()!;
        Assert.Equal(31.25f, away.Fps, 0.1f);
        Assert.Equal((before.Average, before.Low1, before.Low01), (away.Average, away.Low1, away.Low01));
        Draw(1000, 5, true);
        Assert.Equal(200, stats.Read()!.Low1!.Value, 3f);

        // Oyun hiç öne gelmediyse ortalama şimdiki hızdır.
        var never = new FrameStats(Clock);
        for (int i = 1; i <= 100; i++)
            never.Add(i * Clock / 50, counts: false);
        Assert.Equal((50f, 50f, null), (never.Read()!.Fps, never.Read()!.Average, never.Read()!.Low1));
    }

    [Fact]
    public void Lows_are_the_slowest_frames_and_need_enough_of_them()
    {
        // Yüz karede bir 20 ms.
        var times = Enumerable.Range(0, 10_000).Select(i => i % 100 == 50 ? 20.0 : 5.0).ToArray();
        var rates = Frames(times).Read()!;
        Assert.Equal(50, rates.Low1!.Value, 0.5f);
        Assert.Equal(50, rates.Low01!.Value, 0.5f);
        Assert.Equal((null, null), (Frames(times.Take(400)).Read()!.Low1, Frames(times.Take(1000)).Read()!.Low01));
    }

    [Fact]
    public void Pauses_and_mixed_up_records_are_not_frames()
    {
        var stats = Frames(Enumerable.Repeat(10.0, 200).Append(30_000).Concat(Enumerable.Repeat(10.0, 200)));
        Assert.Equal(100, stats.Read()!.Average, 0.5f);
        long newest = stats.Newest!.Value;
        stats.Add(newest - 5);
        stats.Add(newest);
        Assert.Equal(newest, stats.Newest);
        Assert.Equal(10, Assert.Single(stats.Times(1)), 0.01f);
        Assert.Equal(200, stats.Times(5000).Length);
    }

    [Fact]
    public void Very_high_frame_rates_and_long_games_fit()
    {
        var stats = Frames(Enumerable.Repeat(0.2, 100_000));
        Assert.Equal(5000, stats.Read()!.Fps, 20f);
        Assert.Equal(240, stats.Times(240).Length);
    }

    [Fact]
    public void Gpu_counters_are_grouped_by_card()
    {
        const long A = 0x0000D1F5, B = 0x1_0000_0002;
        var usage = GpuCounters.Usage([
            ("pid_10_luid_0x00000000_0x0000D1F5_phys_0_eng_0_engtype_3D", 30), ("pid_11_luid_0x00000000_0x0000D1F5_phys_0_eng_0_engtype_3D", 25),
            ("pid_10_luid_0x00000000_0x0000D1F5_phys_0_eng_3_engtype_Copy", 40), ("pid_10_luid_0x00000001_0x00000002_phys_0_eng_0_engtype_3D", 180), ("bozuk", 99)]);
        Assert.Equal((55f, 100f, 2), (usage[A], usage[B], usage.Count));
        Assert.Equal(1536, GpuCounters.Memory([("luid_0x00000000_0x0000d1f5_phys_0", 1536.0 * 1024 * 1024)])[A]);
    }

    [Theory]
    [InlineData("cs2", true)]
    [InlineData("League of Legends", true)]
    [InlineData("Chrome", false)]
    [InlineData("explorer", false)]
    [InlineData("", false)]
    public void Browsers_and_players_are_not_games(string program, bool expected) => Assert.Equal(expected, GameProgram.CanBe(program));

    [Fact]
    public void Heat_warning_waits_and_does_not_repeat()
    {
        var watch = new HeatWatch();
        static TimeSpan S(int seconds) => TimeSpan.FromSeconds(seconds);
        Assert.Null(watch.Check(HeatWatch.CpuLimit, 50, S(0)));
        Assert.Null(watch.Check(HeatWatch.CpuLimit, 50, S(1)));
        Assert.Null(watch.Check(HeatWatch.CpuLimit, 50, S(2)));       // süre dolmadı
        Assert.Equal(new HeatAlert(HeatWatch.CpuLimit, null), watch.Check(HeatWatch.CpuLimit, 50, S(12)));
        Assert.Null(watch.Check(HeatWatch.CpuLimit, 50, S(60)));
        Assert.NotNull(watch.Check(HeatWatch.CpuLimit, 50, S(700)));
        // Düşünce sayaç sıfırlanır.
        Assert.Null(watch.Check(50, HeatWatch.GpuLimit, S(2000)));
        Assert.Null(watch.Check(50, 50, S(2005)));
        Assert.Null(watch.Check(50, HeatWatch.GpuLimit, S(2020)));
        Assert.Null(watch.Check(50, HeatWatch.GpuLimit, S(2025)));
        Assert.Equal(new HeatAlert(null, HeatWatch.GpuLimit), watch.Check(50, HeatWatch.GpuLimit, S(2031)));
        Assert.Contains("87 °C", PerformanceContent.HeatNotice(new(null, 87)).Text, StringComparison.Ordinal);
    }

    // Oyun sonu raporu.

    private static readonly DateTimeOffset Evening = new(2026, 12, 30, 21, 0, 0, TimeSpan.Zero);

    private static PerformanceReadings Frame(float? fps, float? low = null, float? gpu = null, float? cpu = null, float? usage = null, float? power = null, float? vram = null) =>
        new() { HasFps = true, Fps = fps, Low1 = low, GpuTemperature = gpu, CpuTemperature = cpu, GpuUsage = usage, GpuPower = power, VideoMemory = vram };

    private sealed class Play
    {
        private readonly SessionTracker _tracker = new();

        public int Seconds { get; private set; }
        public List<GameReport> Reports { get; } = [];
        public bool Playing => _tracker.Playing;

        public Play For(int seconds, PerformanceReadings? readings, string? program = null)
        {
            for (int i = 0; i < seconds; i++)
            {
                Seconds++;
                if (_tracker.Step(readings, program, TimeSpan.FromSeconds(Seconds), Evening.AddSeconds(Seconds)) is { } report)
                    Reports.Add(report);
            }
            return this;
        }
    }

    [Fact]
    public void Game_ends_after_twenty_seconds_without_frames()
    {
        var play = new Play().For(400, Frame(100)).For(19, Frame(null));
        Assert.Empty(play.Reports);
        Assert.True(play.Playing);
        play.For(1, Frame(null));
        var report = Assert.Single(play.Reports);
        Assert.Equal((TimeSpan.FromSeconds(399), Evening.AddSeconds(400)), (report.Duration, report.Ended));
        Assert.False(play.Playing);
        play.For(100, Frame(null)).For(100, null);
        Assert.Single(play.Reports);
    }

    [Fact]
    public void Short_gaps_do_not_split_and_closing_Afterburner_ends_at_once()
    {
        var play = new Play().For(200, Frame(100)).For(15, Frame(null)).For(200, Frame(100));
        Assert.Empty(play.Reports);
        play.For(1, null);
        Assert.Equal(TimeSpan.FromSeconds(414), Assert.Single(play.Reports).Duration);
    }

    [Fact]
    public void Short_games_give_no_report()
    {
        Assert.Empty(new Play().For(300, Frame(100)).For(30, Frame(null)).Reports);
        Assert.Single(new Play().For(301, Frame(100)).For(30, Frame(null)).Reports);
    }

    [Fact]
    public void Frames_must_last_ten_seconds_to_count_as_a_game()
    {
        var play = new Play().For(5, Frame(100)).For(1, Frame(null));
        Assert.False(play.Playing);
        // Kesilen ilk parça süreye eklenmez.
        play.For(400, Frame(100)).For(20, Frame(null));
        Assert.Equal(TimeSpan.FromSeconds(399), Assert.Single(play.Reports).Duration);
    }

    [Fact]
    public void A_long_pause_in_polling_starts_a_new_game()
    {
        var tracker = new SessionTracker();
        for (int i = 0; i <= 400; i++)
            Assert.Null(tracker.Step(Frame(100), null, TimeSpan.FromSeconds(i), Evening));
        var report = tracker.Step(Frame(100), null, TimeSpan.FromHours(8), Evening);
        Assert.Equal(TimeSpan.FromSeconds(400), report!.Duration);
        Assert.True(tracker.Playing);
    }

    [Fact]
    public void Time_away_from_the_game_does_not_lower_its_average()
    {
        var tracker = new SessionTracker();
        int at = 0;
        for (; at < 300; at++)
            tracker.Step(Frame(200, low: 150), null, TimeSpan.FromSeconds(at), Evening);
        for (; at < 400; at++)
            tracker.Step(Frame(30, low: 30) with { IsAway = true }, null, TimeSpan.FromSeconds(at), Evening);
        var report = tracker.Step(null, null, TimeSpan.FromSeconds(at), Evening)!;
        Assert.Equal((200f, 150f, TimeSpan.FromSeconds(399)), (report.AverageFps, report.LowFps, report.Duration));
    }

    [Fact]
    public void Averages_are_weighted_by_time_and_maxima_are_kept()
    {
        var tracker = new SessionTracker();
        int at = 0;
        GameReport? Step(PerformanceReadings r, int seconds) => tracker.Step(r, null, TimeSpan.FromSeconds(at += seconds), Evening);
        // 1 sn 60, ardından 100 kez 3 sn 100: (60 + 300 * 100) / 301.
        Step(Frame(60, gpu: 60, cpu: 90, usage: 40, power: 100, vram: 4000), 1);
        for (int i = 0; i < 100; i++)
            Step(Frame(100, gpu: 70, cpu: 80, usage: 80, power: 200, vram: 3000), 3);
        var report = tracker.Step(null, null, TimeSpan.FromSeconds(at + 1), Evening)!;
        Assert.Equal(30060 / 301f, report.AverageFps, 3);
        Assert.Equal((40 + 300 * 80) / 301f, report.GpuUsage!.Value, 3);
        Assert.Equal((100 + 300 * 200) / 301f, report.GpuPower!.Value, 3);
        Assert.Equal((70f, 90f, 4000f), (report.GpuTemperature, report.CpuTemperature, report.VideoMemory));
    }

    [Theory]
    [InlineData(3, 100)]    // 401 okumanın %1'i 5 okuma; 3 kötü okuma yetmez
    [InlineData(5, 20)]
    public void Low_frame_rate_is_the_first_percentile_of_readings(int bad, int expected)
    {
        var report = Assert.Single(new Play().For(401 - bad, Frame(100)).For(bad, Frame(20)).For(20, Frame(null)).Reports);
        Assert.Equal((expected, false), ((int)report.LowFps, report.LowFromAfterburner));
    }

    [Fact]
    public void Afterburners_own_low_is_used_when_it_makes_sense()
    {
        var report = Assert.Single(new Play().For(200, Frame(100, low: 50)).For(200, Frame(100, low: 70)).For(10, Frame(100)).For(1, null).Reports);
        Assert.Equal((70f, true), (report.LowFps, report.LowFromAfterburner));
        // Ortalamanın üstündeki değer bu oyunun olamaz.
        report = Assert.Single(new Play().For(400, Frame(100, low: 500)).For(1, null).Reports);
        Assert.Equal((100f, false), (report.LowFps, report.LowFromAfterburner));
    }

    [Fact]
    public void Missing_values_stay_missing()
    {
        var report = Assert.Single(new Play().For(400, Frame(100)).For(1, null).Reports);
        Assert.Null(report.Game);
        Assert.Equal((null, null, null, null, null), (report.GpuTemperature, report.CpuTemperature, report.GpuUsage, report.GpuPower, report.VideoMemory));
        var page = ReportContent.Page(report, null)!;
        Assert.Equal(["duration", "average", "low"], page.Rows!.Select(r => r.Id));
    }

    [Fact]
    public void Game_is_named_after_the_program_seen_most()
    {
        var play = new Play().For(100, Frame(100), "launcher.exe").For(300, Frame(100), "game.exe").For(50, Frame(100));
        Assert.Equal("game.exe", Assert.Single(play.For(1, null).Reports).Game);
    }

    [Fact]
    public void Long_games_take_no_more_memory()
    {
        var tracker = new SessionTracker();
        var frame = Frame(100, low: 60, gpu: 60, cpu: 70, usage: 90, power: 150, vram: 5000);
        tracker.Step(frame, "game.exe", TimeSpan.Zero, Evening);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 1; i <= 100_000; i++)
            tracker.Step(frame, "game.exe", TimeSpan.FromSeconds(i), Evening);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 4096);
    }

    private static GameReport Report(float average, string? game = "game.exe", int minutes = 42) =>
        new(game, Evening, TimeSpan.FromMinutes(minutes), average, 60, false, 71, 88, 93.6f, 120, 6144);

    private static void InFolder(Action<string> test)
    {
        var folder = Directory.CreateTempSubdirectory("masthead-performance-");
        try
        {
            test(Path.Combine(folder.FullName, "data"));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void Last_ten_reports_survive_a_restart() => InFolder(folder =>
    {
        var store = new ReportStore(folder);
        Assert.Null(store.Last);
        for (int i = 1; i <= 12; i++)
            store.Add(Report(i));
        var reopened = new ReportStore(folder);
        Assert.Equal(Enumerable.Range(3, 10).Select(i => (float)i), reopened.Reports.Select(r => r.AverageFps));
        Assert.Equal(Report(12), reopened.Last);
        Assert.Equal([ReportStore.FileName], Directory.GetFiles(folder).Select(Path.GetFileName));
    });

    [Theory]
    [InlineData("")]
    [InlineData("{ broken")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[null, {}, 5]")]
    public void Corrupt_reports_count_as_none(string content) => InFolder(folder =>
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ReportStore.FileName), content);
        var store = new ReportStore(folder);
        Assert.Empty(store.Reports);
        store.Add(Report(100));
        Assert.Single(new ReportStore(folder).Reports);
    });

    [Fact]
    public void Comparison_is_with_the_previous_report_of_the_same_game() => InFolder(folder =>
    {
        var store = new ReportStore(folder);
        store.Add(Report(100));
        store.Add(Report(50, "other.exe"));
        Assert.Null(store.Previous);
        store.Add(Report(112, "GAME.EXE"));
        Assert.Equal(100, store.Previous!.AverageFps);
        string Note(GameReport now, GameReport before) => ReportContent.Page(now, before)!.Rows!.Single(r => r.Id == "average").Note!;
        Assert.Equal("öncekine göre +12 FPS", Note(store.Last!, store.Previous));
        Assert.Equal("öncekine göre -12 FPS", Note(store.Previous, store.Last!));
        Assert.Equal("öncekiyle aynı", Note(Report(100.2f), Report(99.8f)));
        store.Add(Report(100, null));
        store.Add(Report(100, null));
        Assert.Null(store.Previous);
    });

    [Fact]
    public void Report_page_and_notice_fit_the_limits()
    {
        var page = ReportContent.Page(Report(143.4f, minutes: 125), Report(100))!;
        Assert.Equal((ReportContent.ContentId, true, "Son oyun"), (page.Id, page.PanelOnly, page.Title));
        Assert.StartsWith("game.exe · ", page.Text, StringComparison.Ordinal);
        Assert.Equal(["2 sa 5 dk", "143", "60", "71 °C", "88 °C", "%94", "120 W", "6,0 GB"], page.Rows!.Select(r => r.Text));
        Assert.Equal("ölçümlerin en düşük %1'i", page.Rows!.Single(r => r.Id == "low").Note);
        Assert.True(page.Rows!.Count <= ContentRules.MaxRows);
        Assert.All(page.Rows!, r => Assert.True(r.Label.Length <= ContentRules.MaxLabel && r.Text.Length <= ContentRules.MaxRowText
            && (r.Note?.Length ?? 0) <= ContentRules.MaxRowText, r.Label));
        Assert.Equal("game.exe · 42 dk · ort 143 FPS · düşük 60", ReportContent.Notice(Report(143)).Text);
        Assert.Null(ReportContent.Page(null, null));
    }

    private sealed class Island(params string[] off) : IIslandContext
    {
        public HashSet<string> Off { get; } = [.. off];
        public List<IslandContent> Published { get; } = [];
        public List<IslandContent> Notices { get; } = [];
        public List<string> Removed { get; } = [];
        public bool IsOn(string setting) => !Off.Contains(setting);
        public void Publish(IslandContent content) => Published.Add(content);
        public void Remove(string contentId) => Removed.Add(contentId);
        public void Notify(IslandContent content, TimeSpan? duration = null, bool transient = false, bool dropWhenHidden = false) => Notices.Add(content);
        public void Log(string message, Exception? error = null) { }
    }

    private static void Run(GameReporter reporter, Island island, ref int at, int seconds, PerformanceReadings? readings)
    {
        for (int i = 0; i < seconds; i++)
        {
            at++;
            reporter.Step(island, readings, () => "game.exe", TimeSpan.FromSeconds(at), Evening.AddSeconds(at));
        }
    }

    [Fact]
    public void Finished_game_is_saved_and_announced_once() => InFolder(folder =>
    {
        var island = new Island();
        var reporter = new GameReporter(new ReportStore(folder));
        int at = 0;
        Run(reporter, island, ref at, 400, Frame(100));
        Run(reporter, island, ref at, 120, Frame(null));
        Assert.Single(island.Notices);
        // Rapor yokken sayfa yoktur; aynı içerik yeniden yayınlanmaz.
        Assert.NotNull(Assert.Single(island.Published).Rows);
        Assert.Equal("game.exe", new ReportStore(folder).Last!.Game);
        var restarted = new Island();
        Run(new GameReporter(new ReportStore(folder)), restarted, ref at, 3, null);
        Assert.NotNull(Assert.Single(restarted.Published).Rows);
        Assert.Empty(restarted.Notices);
    });

    [Fact]
    public void Switches_stop_the_notice_the_comparison_and_the_collecting() => InFolder(folder =>
    {
        var store = new ReportStore(folder);
        store.Add(Report(90));
        var island = new Island("report-notice", "report-compare");
        var reporter = new GameReporter(store);
        int at = 0;
        Run(reporter, island, ref at, 400, Frame(100));
        Run(reporter, island, ref at, 20, Frame(null));
        Assert.Equal(2, store.Reports.Count);
        Assert.Empty(island.Notices);
        Assert.Null(island.Published[^1].Rows!.Single(r => r.Id == "average").Note);
        island.Off.Remove("report-compare");
        Run(reporter, island, ref at, 1, null);
        Assert.NotNull(island.Published[^1].Rows!.Single(r => r.Id == "average").Note);

        Run(reporter, island, ref at, 400, Frame(100));
        island.Off.Add("report");
        Run(reporter, island, ref at, 1, Frame(100));
        Assert.False(reporter.Playing);
        Assert.Equal([ReportContent.ContentId], island.Removed);
        island.Off.Remove("report");
        Run(reporter, island, ref at, 30, Frame(null));
        Assert.Equal(2, store.Reports.Count);
    });

    private static byte[] Rtss(uint process, string path, uint time, uint frames = 60, int entrySize = 400, uint signature = RtssReader.Signature)
    {
        var data = new byte[64 + 3 * entrySize];
        void Write(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
        Write(0, signature);
        Write(4, 0x00020015);
        Write(8, (uint)entrySize);
        Write(12, 64);
        Write(16, 3);
        int at = 64 + entrySize;   // ilk giriş boş
        Write(at, process);
        Encoding.Latin1.GetBytes(path).CopyTo(data, at + 4);
        Write(at + 272, time);
        Write(at + 276, frames);
        return data;
    }

    private static string? Program(byte[] data, uint process = 7, uint tick = 10_000, long? capacity = null) =>
        RtssReader.Program((at, buffer) => data.AsSpan((int)at, buffer.Length).CopyTo(buffer), capacity ?? data.Length, process, tick);

    [Fact]
    public void Program_name_comes_without_its_path()
    {
        Assert.Equal("game.exe", Program(Rtss(7, @"C:\Users\someone\Games\game.exe", 9_500)));
        Assert.Null(Program(Rtss(7, @"C:\game.exe", 9_500), process: 8));
        Assert.Null(Program(Rtss(7, @"C:\game.exe", 1_000)));              // çizmeyi bırakmış
        Assert.Null(Program(Rtss(7, @"C:\game.exe", 9_500, frames: 0)));
        Assert.Equal("game.exe", Program(Rtss(7, "game.exe", uint.MaxValue - 100), tick: 200));   // saat başa dönmüş
    }

    [Fact]
    public void Broken_RTSS_memory_is_never_read_outside()
    {
        var data = Rtss(7, @"C:\game.exe", 9_500);
        Assert.Null(Program(Rtss(7, "game.exe", 9_500, signature: 0xDEAD)));
        Assert.Null(Program([]));
        Assert.Null(Program(data, capacity: 64 + 400 + 200));
        foreach (int at in new[] { 4, 8, 12, 16 })
        {
            foreach (uint value in new[] { 0u, 1u, uint.MaxValue })
            {
                var broken = (byte[])data.Clone();
                BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(at), value);
                _ = Program(broken);
            }
        }
    }

    /// <param name="written">Oyunun açılışından beri yazılan kare sayısı; k. karenin süresi k mikrosaniyedir.</param>
    private static byte[] RtssTimes(uint written, bool wraps = true, int entrySize = 12_416)
    {
        var data = Rtss(7, @"C:\game.exe", 9_500, entrySize: entrySize);
        int at = 64 + entrySize;
        for (uint k = written > 1024 ? written - 1023 : 1; k <= written; k++)
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at + 924 + (int)((k - 1) % 1024) * 4), k);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at + 5020), wraps ? written % 1024 : written);
        return data;
    }

    private static float[] Times(byte[] data, int count, long? capacity = null) =>
        RtssReader.FrameTimes((at, buffer) => data.AsSpan((int)at, buffer.Length).CopyTo(buffer), capacity ?? data.Length, 7, 10_000, count);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Frame_times_come_oldest_first_from_the_ring(bool wraps)
    {
        Assert.Equal([0.001f, 0.002f, 0.003f], Times(RtssTimes(3, wraps), 240));
        Assert.Equal([1.023f, 1.024f, 1.025f, 1.026f], Times(RtssTimes(1026, wraps), 4));
        Assert.Equal(1024, Times(RtssTimes(5000, wraps), 5000).Length);
        Assert.Equal(5f, Times(RtssTimes(5000, wraps), 1)[0]);
    }

    [Fact]
    public void Frame_times_are_left_out_when_the_memory_does_not_hold_them()
    {
        Assert.Empty(Times(Rtss(7, "game.exe", 9_500), 240));                       // küçük giriş
        var data = RtssTimes(100);
        Assert.Empty(Times(data, 240, capacity: 64 + 12_416 + 5_000));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 0x00020004);
        Assert.Empty(Times(data, 240));
        data = RtssTimes(100);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(64 + 12_416 + 5020), uint.MaxValue);
        Assert.InRange(Times(data, 240).Length, 0, 240);
    }

    [Fact]
    public void A_smooth_game_is_a_flat_line_and_a_stutter_stands_out()
    {
        float[] smooth = [.. Enumerable.Repeat(16.6f, 100)];
        Assert.All(FrameGraph.Points(smooth), p => Assert.Equal(0.25, p, 3));
        smooth[50] = 100;
        var points = FrameGraph.Points(smooth);
        Assert.Equal(FrameGraph.Frames, points.Length);   // sayı hep aynı, son kare sonda
        Assert.Equal(1, points[190]);
        Assert.Equal(0.25, points[189], 3);
        Assert.Equal(FrameGraph.Frames, FrameGraph.Points([.. Enumerable.Repeat(7f, 1000)]).Length);
        // 500 FPS'de 2 ms yerine 3 ms takılma sayılmaz.
        Assert.InRange(FrameGraph.Points([2, 2, 3, 2])[^2], 0, 0.2);
        Assert.Empty(FrameGraph.Points([5]));
    }

    [Fact]
    public void Graph_is_drawn_under_the_frame_time_or_alone()
    {
        var points = FrameGraph.Points([7, 7, 7]);
        var rows = PerformanceContent.Overlay(Read(Game), All, points);
        Assert.Same(points, Assert.Single(rows, r => r.Graph is not null).Graph);
        Assert.Equal("6,9 ms", rows.Single(r => r.Id == "frametime").Text);
        Assert.Equal(["fps", "lows", "frametime", "gpu", "vram", "cpu", "ram"], rows.Select(r => r.Id));

        rows = PerformanceContent.Overlay(Read(Game), id => id != "frametime", points);
        Assert.Equal(["fps", "lows", "frametime", "gpu", "vram", "cpu", "ram"], rows.Select(r => r.Id));
        Assert.Equal(("", points), (rows[2].Text, rows[2].Graph));
        Assert.All(PerformanceContent.Overlay(Read(Game), All), r => Assert.Null(r.Graph));
        Assert.Empty(PerformanceContent.Overlay(null, All, points));
    }

    [Fact]
    public void Line_stays_over_a_short_gap_and_leaves_after_it()
    {
        var line = new FrameLine();
        line.Step([], TimeSpan.Zero);
        Assert.Null(line.Points);
        line.Step([7, 7, 7], TimeSpan.FromSeconds(10));
        var points = line.Points;
        Assert.NotNull(points);
        line.Step([], TimeSpan.FromSeconds(12));
        Assert.Same(points, line.Points);
        line.Step([], TimeSpan.FromSeconds(14));
        Assert.Null(line.Points);
    }
}
