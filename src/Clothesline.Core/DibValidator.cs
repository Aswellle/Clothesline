using System.Buffers.Binary;

namespace Clothesline.Core;

/// <summary>
/// Validates CF_DIB / CF_DIBV5 payloads without decoding: header sanity,
/// bit depth, compression, stride and total pixel limits (docs/04 §8).
/// The original bytes are preserved; preview conversion happens later.
/// </summary>
public static class DibValidator
{
    public const long MaxPixels = 80_000_000;

    private const int BiRgb = 0;
    private const int BiBitfields = 3;

    /// <summary>Header sizes: BITMAPINFOHEADER=40, BITMAPV4HEADER=108, BITMAPV5HEADER=124.</summary>
    public static bool TryValidate(ReadOnlySpan<byte> payload, bool allowV5Header, out int width, out int height, out string? error)
    {
        width = 0;
        height = 0;
        error = null;

        if (payload.Length < 40)
        {
            error = "dib header too short";
            return false;
        }

        var headerSize = BinaryPrimitives.ReadInt32LittleEndian(payload);
        if (headerSize < 40)
        {
            error = "dib header size invalid";
            return false;
        }

        if (headerSize > 40 && !allowV5Header)
        {
            error = "extended dib header not allowed for CF_DIB";
            return false;
        }

        if (headerSize is not (40 or 108 or 124))
        {
            error = $"unsupported dib header size {headerSize}";
            return false;
        }

        if (payload.Length < headerSize)
        {
            error = "payload shorter than dib header";
            return false;
        }

        width = BinaryPrimitives.ReadInt32LittleEndian(payload[4..]);
        height = BinaryPrimitives.ReadInt32LittleEndian(payload[8..]);
        var planes = BinaryPrimitives.ReadUInt16LittleEndian(payload[12..]);
        var bitCount = BinaryPrimitives.ReadUInt16LittleEndian(payload[14..]);
        var compression = BinaryPrimitives.ReadInt32LittleEndian(payload[16..]);
        var imageSize = BinaryPrimitives.ReadUInt32LittleEndian(payload[20..]);

        var absWidth = Math.Abs(width);
        var absHeight = Math.Abs(height);

        if (absWidth == 0 || absHeight == 0)
        {
            error = "dib empty dimensions";
            return false;
        }

        if (planes < 1)
        {
            error = "dib planes invalid";
            return false;
        }

        if (bitCount is not (1 or 2 or 4 or 8 or 16 or 24 or 32))
        {
            error = $"dib bit depth {bitCount} unsupported";
            return false;
        }

        if (compression is not (BiRgb or BiBitfields))
        {
            error = $"dib compression {compression} unsupported";
            return false;
        }

        if ((long)absWidth * absHeight > MaxPixels)
        {
            error = "dib exceeds pixel limit";
            return false;
        }

        // Palette size for non-BITFIELDS with bitCount <= 8. BI_BITFIELDS with
        // the 40-byte BITMAPINFOHEADER carries 3 mask DWORDs AFTER the header —
        // they belong in the minimum size just like a palette. The V4/V5
        // headers (108/124 bytes) hold their masks inside the header instead,
        // so nothing extra follows them.
        var paletteEntries = compression == BiBitfields
            ? (headerSize < 108 ? 3 : 0)
            : bitCount <= 8 ? (1 << bitCount) : 0;

        // ColorsUsed field can override the palette size; read it defensively.
        var colorsUsed = BinaryPrimitives.ReadUInt32LittleEndian(payload[32..]);
        if (colorsUsed > 0 && bitCount <= 8 && compression == BiRgb)
        {
            paletteEntries = (int)Math.Min(colorsUsed, 1u << bitCount);
        }

        // Long arithmetic throughout: absWidth can be tens of millions and
        // absWidth * bitCount would overflow int32 (docs/03 §4 forbids overflow).
        var stride = ((absWidth * (long)bitCount + 31) / 32) * 4;
        var bitsBytes = stride * absHeight;
        var minSize = (long)headerSize + (long)paletteEntries * 4 + bitsBytes;

        // biSizeImage may legitimately be 0 for BI_RGB; the minimum computation
        // still bounds the payload. Oversized allocations are prevented upstream
        // by the 32 MiB format limit, so only gross inconsistency is rejected here.
        if (payload.Length < minSize)
        {
            error = "dib payload smaller than geometry requires";
            return false;
        }

        if (imageSize != 0 && (long)imageSize + headerSize + (long)paletteEntries * 4 > payload.Length + 4)
        {
            error = "dib image size field inconsistent";
            return false;
        }

        return true;
    }
}
