using System.Security.Cryptography;
using SkiaSharp;

namespace RecompAchievements.Api.Infrastructure.Media;

// One processed upload: a short content hash and one WebP file per requested size, in order.
internal sealed record ProcessedSquareImage(string Hash, byte[][] Files);

/** Turns an upload into safe square images. The real image is decoded (the file name and type are
 *  never trusted), then redrawn from its pixels, so metadata and anything hidden in the file are gone.
 *  Only static JPEG, PNG, and WebP images are accepted; anything else is refused.
**/
internal static class SquareImages
{
    private const int MaxDimension = 6000;
    private const long MaxPixels = 24_000_000;
    private const int WebpQuality = 82;

    /** Returns one file per size, in the given order, and a hash of the largest. With crispUpscale,
     *  an image smaller than a size (pixel art) is enlarged with hard pixel edges instead of smoothed.
     *  maxSide lowers the largest accepted side for small outputs, which bounds the decoding memory.
    **/
    public static ProcessedSquareImage? Process(byte[] upload, IReadOnlyList<int> sizes, bool crispUpscale = false, int maxSide = MaxDimension)
    {
        using var data = SKData.CreateCopy(upload);
        using var codec = SKCodec.Create(data);
        if (codec is null
            || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp)
            || codec.FrameCount > 1
            || codec.Info.Width < 1 || codec.Info.Width > Math.Min(maxSide, MaxDimension)
            || codec.Info.Height < 1 || codec.Info.Height > Math.Min(maxSide, MaxDimension)
            || (long)codec.Info.Width * codec.Info.Height > MaxPixels)
        {
            return null;
        }

        using var decoded = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (codec.GetPixels(decoded.Info, decoded.GetPixels()) is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            return null;
        }

        var files = new byte[sizes.Count][];
        for (var i = 0; i < sizes.Count; i++)
        {
            using var square = DrawSquare(decoded, codec.EncodedOrigin, sizes[i], crispUpscale);
            if (Encode(square) is not { } bytes)
            {
                return null;
            }

            files[i] = bytes;
        }

        var largest = files[sizes.Select((size, index) => (size, index)).MaxBy(entry => entry.size).index];
        return new ProcessedSquareImage(Convert.ToHexStringLower(SHA256.HashData(largest))[..32], files);
    }

    private static byte[]? Encode(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, WebpQuality);
        return encoded?.ToArray();
    }

    // Center-crops to a square and applies the camera's orientation before its metadata is dropped.
    private static SKBitmap DrawSquare(SKBitmap source, SKEncodedOrigin origin, int size, bool crispUpscale)
    {
        var side = Math.Min(source.Width, source.Height);
        var crop = SKRect.Create((source.Width - side) / 2f, (source.Height - side) / 2f, side, side);
        var sampling = crispUpscale && side < size ? new SKSamplingOptions(SKFilterMode.Nearest) : new SKSamplingOptions(SKCubicResampler.Mitchell);
        var output = new SKBitmap(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(output);
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(size / 2f, size / 2f);
        ApplyOrigin(canvas, origin);
        canvas.Translate(-size / 2f, -size / 2f);
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, crop, SKRect.Create(size, size), sampling);
        canvas.Flush();
        return output;
    }

    private static void ApplyOrigin(SKCanvas canvas, SKEncodedOrigin origin)
    {
        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.RotateDegrees(-90);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.RotateDegrees(-90);
                break;
        }
    }
}
