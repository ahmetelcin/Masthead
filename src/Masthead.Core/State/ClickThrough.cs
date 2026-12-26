using Masthead.Core.Display;

namespace Masthead.Core.State;

/// <summary>
/// Seçili tuşa (<see cref="PassKey"/>) basınca ada soluklaşır, tıklamalar alttakine geçer. Tuş bırakılsa da fare adanın yerinden ayrılana kadar
/// sürer; böylece alttakine tuşsuz, normal tıklanır. Fare düğmesi basılıysa bırakılana kadar da sürer: sürüklenen dosya
/// yolda adaya takılmaz.
/// </summary>
public sealed class ClickThrough
{
    private PixelRect _area;

    public bool Active { get; private set; }

    /// <param name="over">Fare adanın üstünde. Tıklamalar geçerken Windows bunu artık söylemez, yere bakılır.</param>
    /// <param name="area">Adanın o an ekranda kapladığı yer.</param>
    /// <param name="busy">Yazılıyor veya adanın çubuğu sürükleniyor.</param>
    /// <param name="held">Fare düğmesi basılı.</param>
    public bool Update(bool over, PixelRect area, int x, int y, bool key, bool busy, bool held = false)
    {
        if (Active)
        {
            Active = held || _area.Contains(x, y);
        }
        else if (over && key && !busy)
        {
            _area = area;
            Active = true;
        }
        return Active;
    }
}
