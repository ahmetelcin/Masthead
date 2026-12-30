namespace Masthead.Performance;

/// <summary>Bir oyunun kare hızı. Zamanlar <c>Stopwatch</c> saatiyledir (QPC).</summary>
/// <param name="Average">Oyun öndeyken çizilen karelerin ortalaması.</param>
/// <param name="Low1">Karelerin en yavaş %1'inin sınırı, FPS olarak.</param>
public sealed record FrameRates(float Fps, float FrameTime, float Average, float? Low1, float? Low01);

/// <summary>
/// Karelerin başladığı anlardan kare hızını çıkarır. Bütün kareler saklanmaz: son kareler halkada, gerisi kare süresi dilimlerinde
/// sayılır; bellek kullanımı oyunun uzunluğuna bağlı değildir. Bir thread yazar, başka biri okuyabilir.
/// </summary>
/// <param name="frequency">Saatin bir saniyedeki adımı.</param>
public sealed class FrameStats(long frequency)
{
    private const int Ring = 2048, Slots = 5000;
    /// <summary>Bir dilimin genişliği (ms).</summary>
    private const double Slot = 0.1;
    /// <summary>Bundan uzun ara kare değil, yükleme veya oyundan çıkıştır (ms).</summary>
    private const double Gap = 1000;
    /// <summary>Düşükler ancak yeterince kare görülünce anlamlıdır.</summary>
    private const int Low1Frames = 500, Low01Frames = 5000;

    private readonly Lock _lock = new();
    private readonly long[] _at = new long[Ring];
    private readonly int[] _slots = new int[Slots];
    private long _count, _counted;
    private double _total;

    /// <param name="counts">Oyun önde. Arkadayken çoğu oyun kendini yavaşlatır; o kareler yalnızca şimdiki hızda görünür.</param>
    public void Add(long at, bool counts = true)
    {
        lock (_lock)
        {
            if (_count > 0)
            {
                double time = Milliseconds(at - Last(0));
                // Birden çok işlemciden gelen kayıtların sırası karışabilir.
                if (time <= 0)
                    return;
                if (time > Gap)
                    _count = 0;
                else if (counts)
                {
                    _slots[Math.Min((int)(time / Slot), Slots - 1)]++;
                    _counted++;
                    _total += time;
                }
            }
            _at[_count++ % Ring] = at;
        }
    }

    /// <summary>Son karenin zamanı; hiç kare yoksa <c>null</c>.</summary>
    public long? Newest
    {
        get
        {
            lock (_lock)
                return _count > 0 ? Last(0) : null;
        }
    }

    /// <returns>Yeterince kare yoksa <c>null</c>.</returns>
    public FrameRates? Read()
    {
        lock (_lock)
        {
            int frames = 0, held = (int)Math.Min(_count, Ring);
            while (frames + 1 < held && Last(0) - Last(frames + 1) <= frequency)
                frames++;
            if (frames < 2)
                return null;
            double time = Milliseconds(Last(0) - Last(frames)) / frames;
            return new((float)(1000 / time), (float)time, (float)(_counted > 0 ? _counted * 1000 / _total : 1000 / time), Low(100, Low1Frames), Low(1000, Low01Frames));
        }
    }

    /// <summary>Son karelerin süreleri (ms), eskiden yeniye.</summary>
    public float[] Times(int most)
    {
        lock (_lock)
        {
            int count = Math.Min(most, (int)Math.Min(_count, Ring) - 1);
            var times = new float[Math.Max(count, 0)];
            for (int i = 0; i < times.Length; i++)
                times[^(i + 1)] = (float)Milliseconds(Last(i) - Last(i + 1));
            return times;
        }
    }

    /// <summary>En yavaş "kaçta bir" karenin sınırı.</summary>
    private float? Low(int share, int least)
    {
        if (_counted < least)
            return null;
        long left = _counted / share;
        int slot = Slots - 1;
        while (slot > 0 && (left -= _slots[slot]) > 0)
            slot--;
        return (float)(1000 / ((slot + 0.5) * Slot));
    }

    private long Last(int back) => _at[(_count - 1 - back) % Ring];

    private double Milliseconds(long ticks) => ticks * 1000.0 / frequency;
}
