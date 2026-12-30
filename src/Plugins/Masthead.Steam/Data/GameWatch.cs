namespace Masthead.Steam;

public readonly record struct GameSession(int App, TimeSpan Time);

/// <summary>Açık oyunun süresini, kapanışını ve mola zamanını izler.</summary>
public sealed class GameWatch
{
    private static readonly TimeSpan BreakEvery = TimeSpan.FromHours(2);

    private int _app;
    private DateTime _since;
    private TimeSpan _last;
    private long _breaks;

    /// <param name="app">Açık oyun; yoksa 0.</param>
    /// <param name="logged">Günlükte yazan başlangıç.</param>
    /// <returns>Açık oturum, yeni kapanan oturum ve şimdi mola önerilecekse geçen süre.</returns>
    public (GameSession? Current, (int App, TimeSpan Time)? Ended, TimeSpan? Break) Update(int app, DateTime now, DateTime? logged)
    {
        (int App, TimeSpan Time)? ended = null;
        bool started = app != _app;
        if (started)
        {
            if (_app != 0)
                ended = (_app, Since(now));
            _app = app;
            _since = logged is { } start && start <= now ? start : now;
        }
        if (app == 0)
            return (null, ended, null);
        _last = Since(now);
        long passed = _last.Ticks / BreakEvery.Ticks;
        // Açılışta geçmiş süre için mola önerilmez.
        TimeSpan? rest = !started && passed > _breaks ? TimeSpan.FromTicks(passed * BreakEvery.Ticks) : null;
        _breaks = started ? passed : Math.Max(_breaks, passed);
        return (new(app, _last), ended, rest);
    }

    private TimeSpan Since(DateTime now) => now > _since ? now - _since : TimeSpan.Zero;
}
