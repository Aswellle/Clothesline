using System.Security.Cryptography;

namespace Clothesline.Core;

/// <summary>
/// Pure payload validators used by the native reader after bytes are copied out
/// of the clipboard. They enforce the documented limits so malformed or oversized
/// data is rejected before decoding, hashing or persistence.
/// </summary>
public static class PayloadValidators
{
    /// <summary>
    /// Validates CF_UNICODETEXT bytes: even length, NUL-terminated within bounds,
    /// strictly decodable UTF-16. Returns the decoded string.
    /// </summary>
    public static bool TryValidateUnicodeText(ReadOnlySpan<byte> payload, out string? text, out string? error)
    {
        text = null;
        error = null;

        if (payload.Length > ClipboardFormats.MaxTextBytes)
        {
            error = $"text payload exceeds {ClipboardFormats.MaxTextBytes} bytes";
            return false;
        }

        if (payload.Length == 0 || (payload.Length & 1) != 0)
        {
            error = "unicode text must have an even byte length";
            return false;
        }

        // A terminating NUL is expected but GlobalSize may report extra allocation
        // padding, so truncate at the first NUL with a bounded scan.
        var charCount = payload.Length / 2;
        var chars = new char[charCount];
        for (var i = 0; i < charCount; i++)
        {
            chars[i] = (char)(payload[i * 2] | (payload[i * 2 + 1] << 8));
        }

        var terminator = Array.IndexOf(chars, '\0');
        var length = terminator >= 0 ? terminator : charCount;

        var candidate = new string(chars, 0, length);

        // Reject lone surrogates: malformed UTF-16 must not be captured silently.
        for (var i = 0; i < length; i++)
        {
            var c = candidate[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= length || !char.IsLowSurrogate(candidate[i + 1]))
                {
                    error = "malformed utf-16 (unpaired high surrogate)";
                    return false;
                }

                i++;
            }
            else if (char.IsLowSurrogate(c))
            {
                error = "malformed utf-16 (unpaired low surrogate)";
                return false;
            }
        }

        text = candidate;
        return true;
    }

    /// <summary>Validates a PNG payload: signature + IHDR sanity + size and pixel limits.</summary>
    public static bool TryValidatePng(ReadOnlySpan<byte> payload, out int width, out int height, out string? error)
    {
        error = null;
        width = 0;
        height = 0;

        if (payload.Length > ClipboardFormats.MaxImageBytes)
        {
            error = $"png payload exceeds {ClipboardFormats.MaxImageBytes} bytes";
            return false;
        }

        if (payload.Length < 33) // signature(8) + IHDR chunk(25)
        {
            error = "png payload too short";
            return false;
        }

        var signature = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        if (!payload[..8].SequenceEqual(signature))
        {
            error = "png signature mismatch";
            return false;
        }

        // IHDR length must be 13 AND the first chunk type must actually be
        // "IHDR": without the type check any 13-byte first chunk passes and
        // the dimensions below are read from arbitrary attacker bytes, which
        // defeats the pixel cap and the downstream decode-size limits.
        var ihdrLen = (payload[8] << 24) | (payload[9] << 16) | (payload[10] << 8) | payload[11];
        if (ihdrLen != 13)
        {
            error = "png IHDR length invalid";
            return false;
        }

        if (payload[12] != 0x49 || payload[13] != 0x48 || payload[14] != 0x44 || payload[15] != 0x52)
        {
            error = "png first chunk is not IHDR";
            return false;
        }

        // IHDR dimensions (big-endian): width at 16, height at 20.
        width = (payload[16] << 24) | (payload[17] << 16) | (payload[18] << 8) | payload[19];
        height = (payload[20] << 24) | (payload[21] << 16) | (payload[22] << 8) | payload[23];
        if (width <= 0 || height <= 0)
        {
            error = "png empty dimensions";
            return false;
        }

        if ((long)width * height > DibValidator.MaxPixels)
        {
            error = "png exceeds pixel limit";
            return false;
        }

        return true;
    }

    public static string ComputeSha256(ReadOnlySpan<byte> payload)
    {
        var hash = SHA256.HashData(payload);
        return Convert.ToHexString(hash);
    }
}
