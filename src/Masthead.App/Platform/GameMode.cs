using System.Windows.Threading;

namespace Masthead.App.Platform;

/// <summary>
/// Herhangi bir ekranda tam ekran oyun veya video var. O sürede acelesi olmayan ağ işleri bekler, yoklamalar seyrekleşir.
/// </summary>
internal static class GameMode
{
    /// <summary>Oyundan kısa süreliğine çıkılınca bekleyen işler hemen başlamasın.</summary>
    private static readonly TimeSpan EndDelay = TimeSpan.FromSeconds(10);

    private static volatile bool _active, _allowed = true;
    private static DispatcherTimer? _end;

    /// <summary>Her thread'den okunabilir.</summary>
    public static bool Active => _active;

    /// <summary>Acelesi olmayan işler beklesin. Kullanıcı kapatabilir. Her thread'den okunabilir.</summary>
    public static bool Quiet => _active && _allowed;

    /// <summary>Oyunda sessiz çalışma seçimi; yalnızca arayüz thread'inden çağrılır.</summary>
    public static void Allow(bool quiet)
    {
        if (quiet == _allowed)
            return;
        _allowed = quiet;
        if (_active)
            Changed?.Invoke();
    }

    /// <summary>Arayüz thread'inde gelir.</summary>
    public static event Action? Changed;

    /// <summary>Yalnızca arayüz thread'inden çağrılır.</summary>
    public static void Set(bool on)
    {
        _end?.Stop();
        if (on == _active)
            return;
        if (on)
        {
            Apply(true);
            return;
        }
        if (_end is null)
        {
            _end = new DispatcherTimer { Interval = EndDelay };
            _end.Tick += (_, _) => { _end.Stop(); Apply(false); };
        }
        _end.Start();
    }

    private static void Apply(bool on)
    {
        _active = on;
        Changed?.Invoke();
    }

    /// <summary>Yoklama aralığı.</summary>
    public static TimeSpan Slower(TimeSpan normal, TimeSpan inGame) => Quiet ? inGame : normal;
}
