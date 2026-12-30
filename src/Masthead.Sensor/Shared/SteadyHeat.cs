namespace Masthead.Sensor;

/// <summary>Son okumaların ortalaması. İşlemcinin anlık sıcaklığı bir saniyede 10 derece oynayabilir; sayı ve uyarı zıplamasın.</summary>
internal sealed class SteadyHeat
{
    private const int Count = 4;

    private readonly Queue<float> _last = new(Count);

    public float Add(float celsius)
    {
        if (_last.Count == Count)
            _last.Dequeue();
        _last.Enqueue(celsius);
        return _last.Average();
    }
}
