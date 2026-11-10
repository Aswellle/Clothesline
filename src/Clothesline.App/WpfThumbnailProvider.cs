using Clothesline.Core;

namespace Clothesline.App;

/// <summary>
/// WPF-backed thumbnail creation adapter. Implements the Core contract with the
/// App's restricted decoder; runs on the capture worker thread.
/// </summary>
public sealed class WpfThumbnailProvider : IThumbnailProvider
{
    private readonly string _thumbnailsDirectory;

    public WpfThumbnailProvider(string thumbnailsDirectory)
    {
        _thumbnailsDirectory = thumbnailsDirectory;
    }

    public ThumbnailResult? TryCreate(ClipboardPayload payload, int width, int height, string contentHash) =>
        payload.FormatId is ClipboardFormats.CfDib or ClipboardFormats.CfDibV5
            ? ThumbnailGenerator.TryCreateFromDib(payload.Data, width, height, _thumbnailsDirectory, contentHash)
            : ThumbnailGenerator.TryCreateFromPng(payload.Data, width, height, _thumbnailsDirectory, contentHash);
}
