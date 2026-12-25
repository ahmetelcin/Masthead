namespace DynamicBaba.Core.State;

/// <summary>Tekerlek hareketini sayfa adımına çevirir: bir çentik bir sayfa. Hassas tekerleklerin küçük adımları birikir.</summary>
public sealed class WheelSteps
{
    private const int Notch = 120;
    private int _rest;

    /// <returns>Aşağı çevirince artı (sonraki sayfa).</returns>
    public int Add(int delta)
    {
        if (Math.Sign(delta) != Math.Sign(_rest))
            _rest = 0;
        _rest += delta;
        int steps = _rest / Notch;
        _rest %= Notch;
        return -steps;
    }
}
