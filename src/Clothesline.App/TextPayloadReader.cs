using System.IO;
using Clothesline.Core;
using Clothesline.Storage;

namespace Clothesline.App;

/// <summary>
/// Loads the validated Unicode text of a stored entry (fallback: the stored
/// preview). Shared by copy, drag-out and the full-text viewer so the three
/// paths never drift apart.
/// </summary>
public static class TextPayloadReader
{
    public static string? Read(ClipEntry? entry, PayloadStore payloads)
    {
        if (entry is null)
        {
            return null;
        }

        foreach (var format in entry.Formats)
        {
            if (format.FormatId != ClipboardFormats.CfUnicodeText)
            {
                continue;
            }

            if (!payloads.ValidatePayload(format.RelativePath, format.ByteLength, format.Sha256))
            {
                continue;
            }

            try
            {
                if (PayloadValidators.TryValidateUnicodeText(payloads.ReadPayload(format.RelativePath), out var text, out _) &&
                    !string.IsNullOrEmpty(text))
                {
                    return text;
                }
            }
            catch (IOException)
            {
                // Corrupt read: fall through to the preview fallback.
            }
        }

        return entry.PreviewText;
    }
}
