namespace DynamicBaba.Core.Display;

public static class IslandPlacement
{
    /// <summary>Pencereyi monitörün üst ortasına yerleştirir.</summary>
    /// <param name="scale">Monitör ölçeği; 1 = 96 DPI.</param>
    public static PixelRect TopCenter(PixelRect monitor, double scale, double width, double height)
    {
        int w = (int)Math.Round(width * scale);
        int h = (int)Math.Round(height * scale);
        int left = monitor.Left + (monitor.Width - w) / 2;
        return new PixelRect(left, monitor.Top, left + w, monitor.Top + h);
    }
}
