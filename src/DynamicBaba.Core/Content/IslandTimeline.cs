namespace DynamicBaba.Core.Content;

/// <summary>
/// Kendi kendine ilerleyen süre. Modül yalnızca bir şey değişince yayınlar (başlama, duraklama, sarma);
/// aradaki saniyeleri ada hesaplar.
/// </summary>
/// <param name="Position">Yayınlandığı andaki konum.</param>
/// <param name="Rate">Oynatma hızı: 1 = normal, 0 = duraklatıldı.</param>
/// <param name="Countdown">Geçen süre yerine kalan süre gösterilir.</param>
/// <param name="CanSeek">Modül sarmayı destekliyor; ancak o zaman çubuk sürüklenebilir.</param>
public sealed record IslandTimeline(
    TimeSpan Duration,
    TimeSpan Position,
    double Rate = 1,
    bool Countdown = false,
    bool CanSeek = false)
{
    /// <summary>Kronometre: sonu yoktur, yalnızca geçen süre gösterilir.</summary>
    public bool Endless { get; init; }

    // Erken uyanan zamanlayıcı aynı saniyeyi yeniden yazmasın.
    private static readonly TimeSpan TickMargin = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan MinTick = TimeSpan.FromMilliseconds(200);

    /// <param name="elapsed">Yayından bu yana geçen süre.</param>
    public TimeSpan PositionAt(TimeSpan elapsed)
    {
        double ticks = Position.Ticks + Math.Max(0, elapsed.Ticks) * Rate;
        return ticks >= Duration.Ticks ? Duration : TimeSpan.FromTicks((long)ticks);
    }

    /// <summary>Kronometrede dakikanın geçen kısmı.</summary>
    public double FractionAt(TimeSpan position) => Endless ? position.TotalMinutes % 1 : Math.Clamp(position / Duration, 0, 1);

    /// <summary>Yazıdaki saniyenin değişmesine kalan süre; süre ilerlemiyorsa <c>null</c>.</summary>
    public TimeSpan? NextTick(TimeSpan elapsed)
    {
        var position = PositionAt(elapsed);
        if (Rate <= 0 || position >= Duration)
            return null;
        long second = TimeSpan.TicksPerSecond;
        long left = Countdown
            ? (Duration - position).Ticks % second is > 0 and var part ? part : second
            : Math.Min(second - position.Ticks % second, (Duration - position).Ticks);
        var wait = left / Rate >= MinTick.Ticks ? TimeSpan.FromTicks((long)(left / Rate)) : MinTick;
        return wait + TickMargin;
    }

    /// <summary>Geçen süre; geri sayımda kalan süre. Geri sayım 0:00'ı ancak bitince gösterir.</summary>
    public string Label(TimeSpan position) => Countdown
        ? Format(TimeSpan.FromSeconds(Math.Ceiling((Duration - position).TotalSeconds)))
        : Format(position);

    public static string Format(TimeSpan time) => time.TotalHours >= 1
        ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
        : $"{time.Minutes}:{time.Seconds:00}";
}
