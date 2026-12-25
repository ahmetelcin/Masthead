namespace DynamicBaba.Core.Animation;

/// <summary>
/// Sönümlü yayın kapalı form çözümü. Kare süresinden bağımsızdır; hedef değişince
/// konum ve hız korunduğu için animasyon yarıda kesildiğinde sıçramaz.
/// </summary>
public sealed class Spring
{
    private readonly double _omega;
    private readonly double _damping;
    private readonly double _epsilon;

    /// <param name="response">Sönümsüz salınım süresi (saniye); küçüldükçe hızlanır.</param>
    /// <param name="damping">1 = salınımsız, 1'den küçük = hafif taşma.</param>
    /// <param name="epsilon">Bu mesafenin altında yay durmuş sayılır.</param>
    public Spring(double value, double response, double damping, double epsilon)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(response);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(damping);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(damping, 1);
        _omega = 2 * Math.PI / response;
        _damping = damping;
        _epsilon = epsilon;
        Value = Target = value;
    }

    public double Value { get; private set; }
    public double Velocity { get; private set; }
    public double Target { get; set; }

    public bool IsSettled => Value == Target && Velocity == 0;

    public void SnapTo(double value)
    {
        Value = Target = value;
        Velocity = 0;
    }

    public void Advance(double seconds)
    {
        if (seconds <= 0 || IsSettled)
            return;

        double d = Value - Target;
        double v = Velocity;
        double decay = Math.Exp(-_damping * _omega * seconds);
        double nextD, nextV;

        if (_damping < 1)
        {
            double wd = _omega * Math.Sqrt(1 - _damping * _damping);
            var (sin, cos) = Math.SinCos(wd * seconds);
            nextD = decay * (d * cos + (v + _damping * _omega * d) / wd * sin);
            nextV = decay * (v * cos - (_damping * _omega * v + _omega * _omega * d) / wd * sin);
        }
        else
        {
            double c = v + _omega * d;
            nextD = decay * (d + c * seconds);
            nextV = decay * (v - c * _omega * seconds);
        }

        // Yalnızca konuma bakmak, hedefin üzerinden hızla geçerken durdurabilirdi.
        if (Math.Abs(nextD) < _epsilon && Math.Abs(nextV) < _epsilon * _omega)
        {
            SnapTo(Target);
            return;
        }

        Value = Target + nextD;
        Velocity = nextV;
    }
}
