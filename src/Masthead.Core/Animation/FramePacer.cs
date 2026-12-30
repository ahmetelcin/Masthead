namespace Masthead.Core.Animation;

/// <summary>
/// Ekran sınırdan hızlıysa kareleri atlar. Sıradaki karenin zamanını biriktirir: ör. 144 Hz ekranda 60 kare,
/// ekranın karelerine tam oturmasa da ortalamada 60 kalır.
/// </summary>
public sealed class FramePacer
{
    private double _due;

    public void Reset() => _due = 0;

    /// <param name="seconds">Karenin zamanı.</param>
    /// <param name="fps">0 ise sınır yok.</param>
    /// <returns>Bu kare çizilsin.</returns>
    public bool IsDue(double seconds, int fps)
    {
        if (fps <= 0)
            return true;
        double frame = 1.0 / fps;
        if (seconds < _due - 0.001)
            return false;
        // Uzun bir aradan sonra birikenler peş peşe çizilmez.
        _due = Math.Max(_due + frame, seconds);
        return true;
    }
}
