namespace Masthead.Performance;

/// <summary>Göstergede çizilen kare süreleri. Kısa bir kesintide eski çizgi kalır, yoksa satır açılıp kapanırdı.</summary>
public sealed class FrameLine
{
    private static readonly TimeSpan Keep = TimeSpan.FromSeconds(3);

    private TimeSpan _seen;

    /// <summary>Çizilecek bir şey yoksa <c>null</c>.</summary>
    public IReadOnlyList<double>? Points { get; private set; }

    /// <param name="times">Son kareler (ms); oyun önde değilse boş.</param>
    public void Step(IReadOnlyList<float> times, TimeSpan now)
    {
        if (FrameGraph.Points(times) is { Length: > 0 } points)
            (Points, _seen) = (points, now);
        else if (now - _seen > Keep)
            Points = null;
    }

    public void Clear() => Points = null;
}
