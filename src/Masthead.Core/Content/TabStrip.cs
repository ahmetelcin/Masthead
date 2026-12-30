namespace Masthead.Core.Content;

/// <summary>
/// Tek satıra sığmayan simgeleri parçalara böler. İlk parçada sağa, sonuncuda sola, ortadakilerde iki yana ok durur;
/// her ok bir simgelik yer kaplar.
/// </summary>
public static class TabStrip
{
    /// <summary>Oklarla birlikte en az bir simge görünsün.</summary>
    private const int Least = 3;

    /// <param name="count">Simge sayısı.</param>
    /// <param name="slots">Satırın aldığı simge sayısı, oklar dahil.</param>
    public static IReadOnlyList<Range> Split(int count, int slots)
    {
        slots = Math.Max(slots, Least);
        if (count <= slots)
            return [new(0, count)];
        var parts = new List<Range> { new(0, slots - 1) };
        int at = slots - 1;
        for (; count - at > slots - 1; at += slots - 2)
            parts.Add(at..(at + slots - 2));
        parts.Add(at..count);
        return parts;
    }

    /// <returns>Simgenin durduğu parça; simge yoksa 0.</returns>
    public static int Of(int index, IReadOnlyList<Range> parts)
    {
        for (int i = 0; i < parts.Count; i++)
        {
            if (index >= parts[i].Start.Value && index < parts[i].End.Value)
                return i;
        }
        return 0;
    }
}
