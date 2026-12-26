namespace Masthead.Core.Display;

/// <summary>Fiziksel piksel cinsinden ekran dikdörtgeni. Sol/üst negatif olabilir.</summary>
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    public bool Intersects(PixelRect other) =>
        Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom;

    public bool Contains(int x, int y) => Left <= x && x < Right && Top <= y && y < Bottom;

    public bool Contains(PixelRect other) =>
        Left <= other.Left && Top <= other.Top && Right >= other.Right && Bottom >= other.Bottom;
}
