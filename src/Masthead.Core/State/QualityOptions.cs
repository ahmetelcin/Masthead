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
}
