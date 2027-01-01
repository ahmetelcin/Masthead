using System.Windows.Threading;

namespace Masthead.App.Platform;

/// <summary>
/// Herhangi bir ekranda tam ekran oyun veya video ya da pencerede bir oyun var. O sürede acelesi olmayan ağ işleri bekler, yoklamalar seyrekleşir.
/// </summary>
internal static class GameMode
{
    /// <summary>Oyundan kısa süreliğine çıkılınca bekleyen işler hemen başlamasın.</summary>
    private static readonly TimeSpan EndDelay = TimeSpan.FromSeconds(10);

    private static volatile bool _active, _busy, _allowed = true;
    private static volatile uint _process, _scaler;
    private static DispatcherTimer? _end;

    /// <summary>Her thread'den okunabilir.</summary>
    public static bool Active => _active;

    /// <summary>Acelesi olmayan işler beklesin. Kullanıcı kapatabilir. Her thread'den okunabilir.</summary>
    public static bool Quiet => _active && _busy && _allowed;

    /// <summary>Tanınan oyunun süreci; yoksa 0. Her thread'den okunabilir.</summary>
    public static uint Process => _process;

    /// <summary>Oyunu büyüten programın süreci; yoksa 0. Her thread'den okunabilir.</summary>
    public static uint Scaler => _scaler;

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
    /// <param name="busy">Kullanıcı oyun modunu kapatmadı.</param>
    public static void Set(bool on, bool busy, uint process, uint scaler)
    {
        _end?.Stop();
        // Oyundan kısa süreliğine çıkılınca son oyun hatırlanır.
        if (on)
        {
            bool changed = busy != _busy;
            (_busy, _process, _scaler) = (busy, process, scaler);
            if (changed && _active)
                Changed?.Invoke();
        }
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
        if (!on)
            _process = _scaler = 0;
        Changed?.Invoke();
    }

    /// <summary>Yoklama aralığı.</summary>
    public static TimeSpan Slower(TimeSpan normal, TimeSpan inGame) => Quiet ? inGame : normal;
}
