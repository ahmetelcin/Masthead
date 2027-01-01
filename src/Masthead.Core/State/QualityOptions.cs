namespace Masthead.Core.State;

/// <summary>Animasyonların akıcılığı ile bilgisayara yükü arasındaki seçim.</summary>
/// <param name="Fps">Saniyedeki en çok kare; 0 ise ekranınki kadar.</param>
/// <param name="Blur">Yeni içerik bulanıktan netleşir.</param>
/// <param name="Shadow">Adanın çevresindeki gölge.</param>
public sealed record QualityOptions(int Fps = 0, bool Blur = true, bool Shadow = true)
{
    public static QualityOptions Performance { get; } = new(60, false, false);
    public static QualityOptions Balanced { get; } = new(60);
    public static QualityOptions Best { get; } = new();

    public static IReadOnlyList<int> Rates { get; } = [30, 60, 120, 0];

    /// <summary>Oyun modunda seçilebilen sınırlar; 0 ise her zamanki kalite.</summary>
    public static IReadOnlyList<int> GameRates { get; } = [0, 60, 30];

    /// <param name="most">Oyun modundaki sınır; kullanıcının zaten daha az seçtiği kare hızını yükseltmez.</param>
    public QualityOptions InGame(int most) => most == 0 ? this : new(Fps == 0 ? most : Math.Min(Fps, most), false, false);
}
