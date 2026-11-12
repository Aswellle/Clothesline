using Clothesline.Core;

namespace Clothesline.App;

/// <summary>
/// Loads the first valid image representation of an entry as PNG bytes
/// (PNG passes through; DIB/DIBV5 converts). Shared by copy-as-PNG, the OCR
/// worker and any future consumer so the validation rules live in one place.
/// </summary>
public static class ImagePayloadReader
{
    public static byte[]? TryReadPng(ClipEntry? entry, IPayloadStore payloads, CancellationToken cancellationToken)
    {
        if (entry is null)
        {
            return null;
        }

        foreach (var format in entry.Formats)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Only image representations qualify: an entry that also keeps
            // text or other formats must never be exported as PNG bytes.
            var isDib = format.FormatId is ClipboardFormats.CfDib or ClipboardFormats.CfDibV5;
            var isPng = format.FormatName.Equals(ClipboardFormats.PngFormatName, StringComparison.OrdinalIgnoreCase);
            if (!isDib && !isPng)
            {
                continue;
            }

            if (!payloads.ValidatePayload(format.RelativePath, format.ByteLength, format.Sha256))
            {
                continue;
            }

            var bytes = payloads.ReadPayload(format.RelativePath);
            if (isDib)
            {
                var converted = CardDragService.ConvertDibToPng(bytes);
                if (converted is not null)
                {
                    return converted;
                }
            }
            else
            {
                return bytes; // PNG payload passes through
            }
        }

        return null;
    }
}
