using System.Globalization;
using System.Text.RegularExpressions;

namespace Masthead.Steam;

/// <param name="Size">Günlükte başlangıcı görülmediyse <c>null</c>.</param>
public readonly record struct SteamFinish(int App, long? Size)
{
    private const long Small = 200L << 20;

    public bool IsSmall => Size < Small;
}

/// <summary>Günlük satırlarından süren indirmeler, bitişler ve açık oyunlar.</summary>
public sealed partial class SteamActivity
{
    private static readonly TimeSpan Repeat = TimeSpan.FromMinutes(1);

    private readonly Dictionary<int, DownloadRun> _runs = [];
    private readonly Dictionary<int, long> _sizes = [];
    private readonly Dictionary<int, DateTime> _running = [], _done = [];
    private readonly List<SteamFinish> _finished = [];
    private SteamLog _log = new();
    private int _latest;

    public IReadOnlyDictionary<int, SteamStart> Active => _log.Active;

    public DownloadRun? Run(int app) => _runs.GetValueOrDefault(app);

    public DateTime? RunningSince(int app) => _running.TryGetValue(app, out var since) ? since : null;

    public IReadOnlyList<SteamFinish> TakeFinished()
    {
        SteamFinish[] taken = [.. _finished];
        _finished.Clear();
        return taken;
    }

    public void Read(string line)
    {
        _log.Read(line);
        if (Stamped().Match(line) is not { Success: true } stamped
            || !DateTime.TryParseExact(stamped.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return;
        string text = stamped.Groups[2].Value;
        if (text.StartsWith("Client version:", StringComparison.Ordinal))
        {
            // Steam yeniden açıldı; öncekilerin bittiği yazılmamış olabilir.
            _log = new();
            _runs.Clear();
            _running.Clear();
        }
        else if (RateLine().Match(text) is { Success: true } rate)
        {
            if (double.TryParse(rate.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double mbps) && mbps < 1e6)
                Run(_latest)?.Sample(time, mbps);
        }
        else if (AppLine().Match(text) is { Success: true } app && int.TryParse(app.Groups[1].Value, CultureInfo.InvariantCulture, out int id))
        {
            ReadApp(id, app.Groups[2].Value, time);
        }
    }

    private void ReadApp(int app, string text, DateTime time)
    {
        if (text.StartsWith("update started", StringComparison.Ordinal))
        {
            if (_log.Active.TryGetValue(app, out var start) && start.Total > 0)
            {
                _runs[app] = new DownloadRun(start.Done, start.Total, time);
                _sizes[app] = start.Total;
                _latest = app;
            }
            else
            {
                _sizes[app] = 0;
            }
        }
        else if (text.StartsWith("state changed", StringComparison.Ordinal))
        {
            if (!_log.Active.ContainsKey(app))
                _runs.Remove(app);
            if (text.Contains("App Running", StringComparison.Ordinal))
                _running.TryAdd(app, time);
            else
                _running.Remove(app);
        }
        else if (text.StartsWith("finished update", StringComparison.Ordinal))
        {
            _runs.Remove(app);
            // Steam aynı bitişi art arda iki kez yazabiliyor.
            if (!_done.TryGetValue(app, out var last) || (time - last).Duration() > Repeat)
                _finished.Add(new(app, _sizes.TryGetValue(app, out long size) ? size : null));
            _done[app] = time;
            _sizes.Remove(app);
        }
    }

    [GeneratedRegex(@"^\[([^\]]+)\] (.*?)\r?$")]
    private static partial Regex Stamped();

    [GeneratedRegex(@"^Current download rate: ([0-9.]+) Mbps")]
    private static partial Regex RateLine();

    [GeneratedRegex(@"^AppID (\d+) (.*)")]
    private static partial Regex AppLine();
}

/// <param name="Done">İnen bayt; bilinmiyorsa <c>null</c>.</param>
/// <param name="Estimated">Hızlardan hesaplandı.</param>
/// <param name="Mbps">Son bildirilen hız; eskidiyse 0.</param>
public readonly record struct DownloadState(long? Done, bool Estimated, double Mbps, TimeSpan? Left);

/// <summary>Kesintisiz bir indirme. İnen miktar hızların zamanla toplamından tahmin edilir.</summary>
public sealed class DownloadRun(long done, long total, DateTime started)
{
    // Steam hızı yaklaşık dakikada bir yazar.
    private static readonly TimeSpan MaxStep = TimeSpan.FromSeconds(150), MaxAhead = TimeSpan.FromSeconds(90);
    private static readonly double LongestLeft = TimeSpan.FromDays(30).TotalSeconds;

    private double _bytes = done, _mbps, _shown;
    private DateTime _last = started;
    private long? _manifest;
    private long _real = done;
    private bool _counted;

    public long Total => total;

    public void Sample(DateTime time, double mbps)
    {
        _bytes += PerSecond(mbps) * Clamp(time - _last, MaxStep).TotalSeconds;
        (_last, _mbps, _counted) = (time, mbps, true);
    }

    /// <summary>Manifestteki gerçek değer; değiştiği an tahmin oradan yeniden başlar.</summary>
    public void Observe(long downloaded, DateTime now)
    {
        if (downloaded > _real)
        {
            _real = Math.Min(downloaded, total);
            if (_manifest is not null && _manifest != downloaded)
                (_bytes, _last, _shown, _counted) = (_real, now, _real, true);
        }
        _manifest = downloaded;
    }

    public DownloadState Estimate(DateTime now)
    {
        bool fresh = (now - _last).Duration() <= MaxStep;
        double mbps = fresh ? _mbps : 0;
        if (!_counted)
            return new(_real > 0 ? _real : null, false, 0, null);
        double ahead = _bytes + PerSecond(_mbps) * Clamp(now - _last, MaxAhead).TotalSeconds;
        // Geri gitmesin; gerçek değer yoksa bitmiş de görünmesin.
        _shown = Math.Max(_shown, Math.Max(Math.Min(ahead, total * 0.99), _real));
        // Durmuş gibi yavaşlayan indirmenin süresi günlerce, hatta sayıya sığmayacak kadar uzun çıkar.
        TimeSpan? left = mbps > 0 && _shown < total * 0.99 && (total - _shown) / PerSecond(mbps) is var seconds && seconds < LongestLeft ? TimeSpan.FromSeconds(seconds) : null;
        return new((long)_shown, _shown - _real > total * 0.005, mbps, left);
    }

    private static double PerSecond(double mbps) => mbps * 1_000_000 / 8;

    private static TimeSpan Clamp(TimeSpan step, TimeSpan max) => step < TimeSpan.Zero ? TimeSpan.Zero : step > max ? max : step;
}
