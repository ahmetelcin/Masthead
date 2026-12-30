namespace Masthead.GHelper;

/// <summary>İşlemci ısısı eşiğin üstünde bir süre kalırsa haber verir; sık tekrar etmez.</summary>
public sealed class HeatAlarm
{
    public const int Threshold = 95;
    private const int Readings = 3;
    private static readonly TimeSpan Lasting = TimeSpan.FromSeconds(20), MaxGap = TimeSpan.FromMinutes(1), Repeat = TimeSpan.FromMinutes(10);

    private int _count;
    private TimeSpan _since, _last;
    private TimeSpan? _warned;

    /// <param name="now">Geriye gitmeyen bir saat.</param>
    /// <returns>Şimdi uyarılmalı.</returns>
    public bool Check(int? temperature, TimeSpan now)
    {
        if (temperature is not >= Threshold)
        {
            _count = 0;
            return false;
        }
        // Arada okuma yoksa (uyku, kapalı ayar) süre baştan başlar.
        if (_count == 0 || now - _last > MaxGap)
        {
            _count = 0;
            _since = now;
        }
        _count++;
        _last = now;
        if (_count < Readings || now - _since < Lasting || now - _warned < Repeat)
            return false;
        _warned = now;
        return true;
    }
}
