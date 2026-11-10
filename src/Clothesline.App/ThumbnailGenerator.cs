using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clothesline.App;

/// <summary>
/// Restricted thumbnail generation: the decoder is capped at 420 px on the long
/// edge via DecodePixelWidth/Height (no full-size decode, no post-scale), then
/// re-encoded to PNG in the app-owned thumbnails directory. Failures return
/// null (the card shows an explanatory state); original payloads are never
/// modified. Runs on the capture worker thread — never the UI thread.
/// </summary>
public static class ThumbnailGenerator
{
    public const int MaxEdgePixels = 420;

    public sealed record Result(string RelativePath, int PixelWidth, int PixelHeight);

    /// <summary>Creates a thumbnail from a PNG payload with known dimensions.</summary>
    public static Result? TryCreateFromPng(byte[] png, int width, int height, string thumbnailsDirectory, string contentHash)
    {
        try
        {
            return Create(png, width, height, thumbnailsDirectory, contentHash);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Creates a thumbnail from a CF_DIB/CF_DIBV5 payload by wrapping it with a
    /// BITMAPFILEHEADER so the WPF BMP decoder can read it.
    /// </summary>
    public static Result? TryCreateFromDib(byte[] dib, int width, int height, string thumbnailsDirectory, string contentHash)
    {
        try
        {
            if (dib.Length < 40)
            {
                return null;
            }

            var headerSize = BitConverter.ToInt32(dib, 0);
            if (headerSize < 40 || dib.Length < headerSize)
            {
                return null;
            }

            // Palette entries for <= 8 bpp (BI_RGB); BI_BITFIELDS adds 3 DWORD masks.
            var bitCount = BitConverter.ToUInt16(dib, 14);
            var compression = BitConverter.ToInt32(dib, 16);
            var paletteEntries = compression == 3 ? 3 : bitCount <= 8 ? (1 << bitCount) : 0;
            var colorsUsed = compression == 3 ? 3u : BitConverter.ToUInt32(dib, 32);
            if (colorsUsed > 0 && bitCount <= 8 && compression == 0)
            {
                paletteEntries = (int)Math.Min(colorsUsed, 1u << bitCount);
            }

            var offset = 14 + headerSize + paletteEntries * 4;
            var bmp = new byte[14 + dib.Length];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            BitConverter.GetBytes(bmp.Length).CopyTo(bmp, 2);
            BitConverter.GetBytes(offset).CopyTo(bmp, 10);
            dib.CopyTo(bmp, 14);

            return Create(bmp, width, height, thumbnailsDirectory, contentHash);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private static Result Create(byte[] bytes, int width, int height, string thumbnailsDirectory, string contentHash)
    {
        if (width <= 0 || height <= 0)
        {
            throw new InvalidOperationException("invalid source dimensions");
        }

        var image = new BitmapImage();
        using (var stream = new MemoryStream(bytes))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;

            // Restricted decode: cap the long edge at the decoder level so the
            // full-resolution bitmap is never materialized.
            var longEdgeIsWidth = width >= height;
            if (longEdgeIsWidth && width > MaxEdgePixels)
            {
                image.DecodePixelWidth = MaxEdgePixels;
            }
            else if (!longEdgeIsWidth && height > MaxEdgePixels)
            {
                image.DecodePixelHeight = MaxEdgePixels;
            }

            image.EndInit();
        }

        if (image.PixelWidth <= 0 || image.PixelHeight <= 0)
        {
            throw new InvalidOperationException("decoded image has no pixels");
        }

        image.Freeze();

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = new MemoryStream();
        encoder.Save(output);
        var pngBytes = output.ToArray();

        var fileName = $"{contentHash.ToLowerInvariant()}.png";
        var fullPath = Path.Combine(thumbnailsDirectory, fileName);
        if (!File.Exists(fullPath))
        {
            File.WriteAllBytes(fullPath, pngBytes);
        }

        return new Result($"thumbnails{Path.DirectorySeparatorChar}{fileName}", width, height);
    }
}
