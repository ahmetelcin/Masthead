namespace DynamicBaba.Core.Display;

/// <summary>Fiziksel piksel cinsinden ekran dikdörtgeni. Sol/üst negatif olabilir.</summary>
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    public bool Contains(PixelRect other) =>
        Left <= other.Left && Top <= other.Top && Right >= other.Right && Bottom >= other.Bottom;
}
