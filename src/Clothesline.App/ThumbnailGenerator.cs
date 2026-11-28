using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Clothesline.Core;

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

    /// <summary>Creates a thumbnail from a PNG payload with known dimensions.</summary>
    public static ThumbnailResult? TryCreateFromPng(byte[] png, int width, int height, string thumbnailsDirectory, string contentHash)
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
    /// BITMAPFILEHEADER (shared <see cref="DibWrapper"/>) so the WPF BMP decoder
    /// can read it.
    /// </summary>
    public static ThumbnailResult? TryCreateFromDib(byte[] dib, int width, int height, string thumbnailsDirectory, string contentHash)
    {
        try
        {
            var bmp = DibWrapper.TryWrapToBmp(dib);
            if (bmp is null)
            {
                return null;
            }

            return Create(bmp, width, height, thumbnailsDirectory, contentHash);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private static ThumbnailResult Create(byte[] bytes, int width, int height, string thumbnailsDirectory, string contentHash)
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

        return new ThumbnailResult($"thumbnails{Path.DirectorySeparatorChar}{fileName}", width, height);
    }
}
