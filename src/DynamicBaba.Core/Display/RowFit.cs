namespace DynamicBaba.Core.Display;

public static class RowFit
{
    /// <summary>Baştan başlayarak sığan satır sayısı. İlk satır sığmasa da gösterilir.</summary>
    public static int Count(IReadOnlyList<double> heights, double available)
    {
        double used = 0;
        for (int i = 0; i < heights.Count; i++)
        {
            used += heights[i];
            if (used > available)
                return Math.Max(i, 1);
        }
        return heights.Count;
    }
}
