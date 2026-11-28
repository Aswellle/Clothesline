using System;
using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class DibWrapperTests
{
    private static byte[] MinimalDib(int headerSize = 40, int extra = 8)
    {
        var dib = new byte[headerSize + extra];
        BitConverter.GetBytes(headerSize).CopyTo(dib, 0);
        BitConverter.GetBytes(2).CopyTo(dib, 4); // width
        BitConverter.GetBytes(2).CopyTo(dib, 8); // height
        BitConverter.GetBytes((short)1).CopyTo(dib, 12); // planes
        BitConverter.GetBytes((short)32).CopyTo(dib, 14); // bitCount
        return dib;
    }

    [Fact]
    public void Wraps_a_minimal_dib_with_a_bitmap_file_header()
    {
        var dib = MinimalDib();

        var bmp = DibWrapper.TryWrapToBmp(dib);

        Assert.NotNull(bmp);
        Assert.Equal(dib.Length + DibWrapper.FileHeaderSize, bmp!.Length);
        Assert.Equal((byte)'B', bmp[0]);
        Assert.Equal((byte)'M', bmp[1]);
        Assert.Equal(bmp.Length, BitConverter.ToInt32(bmp, 2)); // file size
        Assert.Equal(DibWrapper.FileHeaderSize + 40, BitConverter.ToInt32(bmp, 10)); // pixel offset
        // The DIB is copied verbatim behind the file header.
        Assert.Equal(dib, bmp[DibWrapper.FileHeaderSize..]);
    }

    [Fact]
    public void Short_payloads_and_out_of_range_headers_are_rejected()
    {
        Assert.Null(DibWrapper.TryWrapToBmp(new byte[10]));
        Assert.Null(DibWrapper.TryWrapToBmp(Array.Empty<byte>()));
        Assert.Null(DibWrapper.TryWrapToBmp(null!));

        // Header claims more bytes than the payload carries.
        var over = MinimalDib(headerSize: 40, extra: 2);
        BitConverter.GetBytes(1000).CopyTo(over, 0);
        Assert.Null(DibWrapper.TryWrapToBmp(over));
    }

    [Fact]
    public void Bitfields_palette_reserve_is_applied()
    {
        // BI_BITFIELDS (3) with a V5-style 124-byte header: 3 mask DWORDs follow.
        var dib = MinimalDib(headerSize: 124);
        BitConverter.GetBytes(3).CopyTo(dib, 16); // compression = BI_BITFIELDS

        var bmp = DibWrapper.TryWrapToBmp(dib);

        Assert.NotNull(bmp);
        Assert.Equal(DibWrapper.FileHeaderSize + 124 + 3 * 4, BitConverter.ToInt32(bmp!, 10));
    }
}
