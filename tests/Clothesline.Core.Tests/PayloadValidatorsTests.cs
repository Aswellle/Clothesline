using System.Text;
using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class PayloadValidatorsTests
{
    private static byte[] Utf16(string text, bool includeTerminator = true)
    {
        var bytes = Encoding.Unicode.GetBytes(text);
        if (!includeTerminator)
        {
            return bytes;
        }

        var withTerminator = new byte[bytes.Length + 2];
        Array.Copy(bytes, withTerminator, bytes.Length);
        return withTerminator;
    }

    [Fact]
    public void Valid_unicode_text_round_trips()
    {
        var ok = PayloadValidators.TryValidateUnicodeText(Utf16("hello 你好 \U0001F600"), out var text, out var error);

        Assert.True(ok, error);
        Assert.Equal("hello 你好 \U0001F600", text);
    }

    [Fact]
    public void Terminator_padding_is_truncated()
    {
        // GlobalSize can report allocation padding after the terminator.
        var payload = new byte[] { 0x68, 0x00, 0x00, 0x00, 0xAA, 0xBB, 0xCC, 0xDD };

        var ok = PayloadValidators.TryValidateUnicodeText(payload, out var text, out _);

        Assert.True(ok);
        Assert.Equal("h", text);
    }

    [Fact]
    public void Odd_byte_length_is_rejected()
    {
        var ok = PayloadValidators.TryValidateUnicodeText(new byte[] { 0x68, 0x00, 0x61 }, out _, out var error);

        Assert.False(ok);
        Assert.NotNull(error);
    }

    [Fact]
    public void Empty_payload_is_rejected()
    {
        Assert.False(PayloadValidators.TryValidateUnicodeText(Array.Empty<byte>(), out _, out _));
    }

    [Fact]
    public void Unpaired_high_surrogate_is_rejected()
    {
        // U+0061 'a' followed by lone high surrogate D800.
        var payload = new byte[] { 0x61, 0x00, 0x00, 0xD8, 0x00, 0x00 };

        var ok = PayloadValidators.TryValidateUnicodeText(payload, out _, out var error);

        Assert.False(ok);
        Assert.Contains("surrogate", error);
    }

    [Fact]
    public void Unpaired_low_surrogate_is_rejected()
    {
        var payload = new byte[] { 0x00, 0xDC, 0x00, 0x00 };

        var ok = PayloadValidators.TryValidateUnicodeText(payload, out _, out _);

        Assert.False(ok);
    }

    [Fact]
    public void Oversize_text_is_rejected()
    {
        var payload = new byte[ClipboardFormats.MaxTextBytes + 2];

        var ok = PayloadValidators.TryValidateUnicodeText(payload, out _, out var error);

        Assert.False(ok);
        Assert.Contains("exceeds", error);
    }

    [Fact]
    public void Valid_png_passes_signature_check()
    {
        var png = new byte[]
        {
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, // signature
            0x00, 0x00, 0x00, 0x0D,                          // IHDR length = 13
            0x49, 0x48, 0x44, 0x52,                          // "IHDR"
            0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0,           // 1x1, bit depth 8, RGBA
            0x1F, 0x15, 0xC4, 0x89,                          // fake CRC
            0, 0, 0, 0,                                      // fake IEND length
            0x49, 0x45, 0x4E, 0x44,                          // "IEND"
            0xAE, 0x42, 0x60, 0x82,                          // IEND CRC
        };

        var ok = PayloadValidators.TryValidatePng(png, out _, out _, out var error);

        Assert.True(ok, error);
    }

    private static byte[] PngWithDimensions(int width, int height, string firstChunkType = "IHDR")
    {
        var png = new byte[40];
        var signature = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        signature.CopyTo(png, 0);
        png[11] = 0x0D; // first chunk length = 13
        // Chunk type at bytes 12-15; the validator requires it to be IHDR.
        var type = Encoding.ASCII.GetBytes(firstChunkType);
        type.CopyTo(png, 12);
        png[16] = (byte)(width >> 24);
        png[17] = (byte)(width >> 16);
        png[18] = (byte)(width >> 8);
        png[19] = (byte)width;
        png[20] = (byte)(height >> 24);
        png[21] = (byte)(height >> 16);
        png[22] = (byte)(height >> 8);
        png[23] = (byte)height;
        return png;
    }

    [Theory]
    [InlineData("JUNK")]
    [InlineData("junk")]
    public void First_chunk_that_is_not_IHDR_is_rejected(string chunkType)
    {
        // Without the type check any 13-byte first chunk passes and the
        // dimensions are read from arbitrary bytes, defeating the pixel cap
        // and the decoder-level size limits downstream.
        var png = PngWithDimensions(100, 50, chunkType);

        var ok = PayloadValidators.TryValidatePng(png, out _, out _, out var error);

        Assert.False(ok);
        Assert.Contains("IHDR", error);
    }

    [Fact]
    public void Png_declaring_over_pixel_limit_is_rejected()
    {
        // 40000 x 40000 = 1600 MP > 80 MP — a "PNG bomb" header on a small file.
        var png = PngWithDimensions(40000, 40000);

        var ok = PayloadValidators.TryValidatePng(png, out _, out _, out var error);

        Assert.False(ok);
        Assert.Contains("pixel", error);
    }

    [Fact]
    public void Png_with_valid_dimensions_passes_header_check()
    {
        var png = PngWithDimensions(1920, 1080);

        var ok = PayloadValidators.TryValidatePng(png, out _, out _, out var error);

        Assert.True(ok, error);
    }

    [Fact]
    public void Png_with_zero_dimensions_is_rejected()
    {
        Assert.False(PayloadValidators.TryValidatePng(PngWithDimensions(0, 10), out _, out _, out _));
    }

    [Fact]
    public void Broken_png_signature_is_rejected()
    {
        var data = new byte[64];
        data[0] = 0x12;

        var ok = PayloadValidators.TryValidatePng(data, out _, out _, out var error);

        Assert.False(ok);
        Assert.NotNull(error);
    }

    [Fact]
    public void Sha256_is_deterministic_hex()
    {
        var h1 = PayloadValidators.ComputeSha256(new byte[] { 1, 2, 3 });
        var h2 = PayloadValidators.ComputeSha256(new byte[] { 1, 2, 3 });

        Assert.Equal(h1, h2);
        Assert.Equal(64, h1.Length);
    }
}
