namespace DynamicBaba.Core.Content;

/// <summary>Sığmayan kaynakları gruplara böler: hepsi sığıyorsa tek grup, sığmıyorsa üçer üçer ve "+N".</summary>
public static class SourceGroups
{
    public const int Slots = 4;
    private const int PerGroup = Slots - 1;

    public static int Count(int sources) => sources <= Slots ? 1 : (sources + PerGroup - 1) / PerGroup;

    /// <summary>Kaynağın durduğu grup.</summary>
    public static int Of(int index, int sources) => sources <= Slots ? 0 : Math.Max(0, index) / PerGroup;

    public static Range Shown(int group, int sources) =>
        sources <= Slots ? ..sources : Start(group, sources)..(Start(group, sources) + PerGroup);

    /// <summary>Son grup eksik kalmasın diye bir öncekinden tamamlanır; şeridin boyu hep aynıdır.</summary>
    private static int Start(int group, int sources) => Math.Min(group * PerGroup, sources - PerGroup);
}
