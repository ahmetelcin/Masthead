namespace Masthead.Core.Modules;

/// <summary>Ulaşılamayan sunucu, hata sürdükçe daha seyrek denenir.</summary>
public static class RetryRule
{
    private static readonly TimeSpan First = TimeSpan.FromMinutes(1);

    /// <param name="failures">Art arda kaç kez ulaşılamadı; ilk hatada 1.</param>
    /// <param name="most">En uzun bekleme.</param>
    public static TimeSpan After(int failures, TimeSpan most)
    {
        var wait = First * Math.Pow(2, Math.Clamp(failures - 1, 0, 20));
        return wait < most ? wait : most;
    }
}
