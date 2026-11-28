using System;

namespace Clothesline.Core;

/// <summary>
/// Wraps a CF_DIB/CF_DIBV5 payload in a BITMAPFILEHEADER so a BMP decoder can
/// read it. Shared by thumbnail generation and copy-as-PNG — the palette and
/// offset arithmetic must not drift between them again.
/// </summary>
public static class DibWrapper
{
    public const int FileHeaderSize = 14;

    /// <summary>Returns the BMP bytes, or null when the payload cannot be a
    /// valid DIB (too short, header size out of range).</summary>
    public static byte[]? TryWrapToBmp(byte[] dib)
    {
        if (dib is null || dib.Length < 40)
        {
            return null;
        }

        var headerSize = BitConverter.ToInt32(dib, 0);
        if (headerSize < 40 || dib.Length < headerSize)
        {
            return null;
        }

        // Palette entries for <= 8 bpp (BI_RGB). BI_BITFIELDS adds 3 mask
        // DWORDs AFTER the header — but only for the 40-byte
        // BITMAPINFOHEADER: the V4/V5 headers (108/124 bytes) carry their
        // masks inside the header itself (offsets 40-55), so there is
        // nothing extra between header and pixels there.
        var bitCount = BitConverter.ToUInt16(dib, 14);
        var compression = BitConverter.ToInt32(dib, 16);
        var bitfieldsMaskAfterHeader = compression == 3 && headerSize < 108 ? 3 : 0;
        var paletteEntries = bitfieldsMaskAfterHeader != 0
            ? bitfieldsMaskAfterHeader
            : bitCount <= 8 ? (1 << bitCount) : 0;
        var colorsUsed = compression == 3 ? 0u : BitConverter.ToUInt32(dib, 32);
        if (colorsUsed > 0 && bitCount <= 8 && compression == 0)
        {
            paletteEntries = (int)Math.Min(colorsUsed, 1u << bitCount);
        }

        var offset = FileHeaderSize + headerSize + paletteEntries * 4;
        var bmp = new byte[FileHeaderSize + dib.Length];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BitConverter.GetBytes(bmp.Length).CopyTo(bmp, 2);
        BitConverter.GetBytes(offset).CopyTo(bmp, 10);
        dib.CopyTo(bmp, FileHeaderSize);
        return bmp;
    }
}
