using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Masthead.Core.Content;

namespace Masthead.Progress;

internal static class ProgressIcon
{
    public static IslandIcon Of(Bitmap bitmap)
    {
        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        return new IslandIcon(Png: png.ToArray());
    }
}
