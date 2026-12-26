using System.IO;
using Masthead.App.Platform;
using Masthead.Core.Media;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Masthead.App.Modules;

/// <summary>Şarkı kapağını okur ve adada kullanılacak küçük kare PNG'ye çevirir.</summary>
internal static class CoverImage
{
    private const uint Side = 168;
    private const ulong MaxBytes = 8 * 1024 * 1024;

    public static async Task<byte[]?> ReadAsync(IRandomAccessStreamReference reference)
    {
        using var stream = await reference.OpenReadAsync().OnPool();
        if (stream.Size is 0 or > MaxBytes)
            return null;
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        uint length = await reader.LoadAsync((uint)stream.Size).AsTask().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        var bytes = new byte[length];
        reader.ReadBytes(bytes);
        return bytes;
    }

    /// <returns>Square: kesilmeden önce de kareydi.</returns>
    public static async Task<(byte[] Png, bool Square)> ToPngAsync(byte[] image)
    {
        using var input = new MemoryStream(image);
        var decoder = await BitmapDecoder.CreateAsync(input.AsRandomAccessStream()).OnPool();
        double scale = (double)Side / Math.Min(decoder.PixelWidth, decoder.PixelHeight);
        uint width = Math.Max(Side, (uint)Math.Round(decoder.PixelWidth * scale));
        uint height = Math.Max(Side, (uint)Math.Round(decoder.PixelHeight * scale));
        var transform = new BitmapTransform
        {
            ScaledWidth = width,
            ScaledHeight = height,
            InterpolationMode = BitmapInterpolationMode.Fant,
            Bounds = new BitmapBounds { X = (width - Side) / 2, Y = (height - Side) / 2, Width = Side, Height = Side },
        };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).OnPool();

        using var output = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output).OnPool();
        encoder.SetSoftwareBitmap(bitmap);
        await Task.Run(() => encoder.FlushAsync().AsTask()).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        using var result = new MemoryStream();
        output.AsStreamForRead().CopyTo(result);
        return (result.ToArray(), SongRule.IsSquare(decoder.PixelWidth, decoder.PixelHeight));
    }
}
