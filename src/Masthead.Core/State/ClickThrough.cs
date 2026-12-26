using Masthead.Core.Display;

namespace Masthead.Core.State;

/// <summary>
/// Ctrl'ye basınca ada soluklaşır, tıklamalar alttakine geçer. Tuş bırakılsa da fare adanın yerinden ayrılana kadar
/// sürer; böylece alttakine Ctrl'siz, normal tıklanır.
/// </summary>
public sealed class ClickThrough
{
    private PixelRect _area;

    public bool Active { get; private set; }

    /// <param name="over">Fare adanın üstünde. Tıklamalar geçerken Windows bunu artık söylemez, yere bakılır.</param>
    /// <param name="area">Adanın o an ekranda kapladığı yer.</param>
    /// <param name="busy">Yazılıyor veya sürükleniyor.</param>
    public bool Update(bool over, PixelRect area, int x, int y, bool key, bool busy)
    {
        if (Active)
        {
            Active = _area.Contains(x, y);
        }
        else if (over && key && !busy)
        {
            _area = area;
            Active = true;
        }
        return Active;
    }
}
