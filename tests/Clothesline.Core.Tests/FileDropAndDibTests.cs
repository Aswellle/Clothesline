using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class FileDropParserTests
{
    private static byte[] BuildHDrop(params string[] paths) => FileDropParser.BuildHDrop(paths);

    [Fact]
    public void Round_trip_single_path()
    {
        var payload = BuildHDrop(@"C:\Users\test\报告.docx");

        var ok = FileDropParser.TryParse(payload, out var paths, out var error);

        Assert.True(ok, error);
        Assert.Equal(new[] { @"C:\Users\test\报告.docx" }, paths);
    }

    [Fact]
    public void Round_trip_multiple_paths_with_unicode()
    {
        var payload = BuildHDrop(@"C:\a.txt", @"D:\文件夹\图片.png", @"E:\视频\v1.mp4");

        var ok = FileDropParser.TryParse(payload, out var paths, out _);

        Assert.True(ok);
        Assert.Equal(3, paths.Length);
        Assert.Equal(@"D:\文件夹\图片.png", paths[1]);
    }

    [Fact]
    public void Ansi_hdrop_is_rejected()
    {
        var buffer = new byte[FileDropParser.DropFilesHeaderSize + 10];
        BitConverter.GetBytes(FileDropParser.DropFilesHeaderSize).CopyTo(buffer, 0);
        // fWide = 0 at offset 16
        BitConverter.GetBytes(0).CopyTo(buffer, 16);

        var ok = FileDropParser.TryParse(buffer, out _, out var error);

        Assert.False(ok);
        Assert.Contains("ansi", error);
    }

    [Fact]
    public void Too_many_paths_is_rejected()
    {
        var paths = Enumerable.Range(0, ClipboardFormats.MaxFilePaths + 1)
            .Select(i => $"C:\\f{i}.txt").ToArray();

        Assert.Throws<ArgumentOutOfRangeException>(() => BuildHDrop(paths));
    }

    [Fact]
    public void Overlong_path_is_rejected_on_parse()
    {
        // BuildHDrop rejects overlong paths by contract, so craft the payload manually.
        var longPath = "C:\\" + new string('a', ClipboardFormats.MaxFilePathChars + 1) + ".txt";
        var pathBytes = System.Text.Encoding.Unicode.GetBytes(longPath);
        var payload = new byte[FileDropParser.DropFilesHeaderSize + pathBytes.Length + 4];
        BitConverter.GetBytes(FileDropParser.DropFilesHeaderSize).CopyTo(payload, 0);
        BitConverter.GetBytes(1).CopyTo(payload, 16);
        pathBytes.CopyTo(payload, FileDropParser.DropFilesHeaderSize);

        var ok = FileDropParser.TryParse(payload, out _, out var error);

        Assert.False(ok);
        Assert.Contains("max length", error);
    }

    [Fact]
    public void Truncated_header_is_rejected()
    {
        Assert.False(FileDropParser.TryParse(new byte[10], out _, out _));
    }

    [Fact]
    public void Empty_path_list_is_rejected()
    {
        // Valid header (pFiles=20, fWide=1) followed by only a double NUL.
        var buffer = new byte[FileDropParser.DropFilesHeaderSize + 2];
        BitConverter.GetBytes(FileDropParser.DropFilesHeaderSize).CopyTo(buffer, 0);
        BitConverter.GetBytes(1).CopyTo(buffer, 16);

        var ok = FileDropParser.TryParse(buffer, out _, out var error);

        Assert.False(ok);
        Assert.Contains("empty", error);
    }
}

public class DibValidatorTests
{
    private static byte[] BuildDib(int width, int height, ushort bitCount, int headerSize = 40, int compression = 0, int extraAfterHeader = 0)
    {
        var dib = new byte[headerSize];
        BitConverter.GetBytes(headerSize).CopyTo(dib, 0);
        BitConverter.GetBytes(width).CopyTo(dib, 4);
        BitConverter.GetBytes(height).CopyTo(dib, 8);
        BitConverter.GetBytes((short)1).CopyTo(dib, 12);        // planes
        BitConverter.GetBytes(bitCount).CopyTo(dib, 14);        // bit count
        BitConverter.GetBytes(compression).CopyTo(dib, 16);
        var stride = ((Math.Abs(width) * (long)bitCount + 31) / 32) * 4;
        BitConverter.GetBytes(stride * Math.Abs(height)).CopyTo(dib, 20);
        var pixelBytes = (int)Math.Min(stride * Math.Abs(height), int.MaxValue - headerSize - extraAfterHeader);
        var full = new byte[checked(headerSize + extraAfterHeader + pixelBytes)];
        dib.CopyTo(full, 0);
        return full;
    }

    [Fact]
    public void Valid_24bit_dib_passes()
    {
        var ok = DibValidator.TryValidate(BuildDib(16, 8, 24), allowV5Header: false, out var w, out var h, out var error);

        Assert.True(ok, error);
        Assert.Equal(16, w);
        Assert.Equal(8, h);
    }

    [Fact]
    public void V5_header_allowed_only_when_permitted()
    {
        var dib = BuildDib(16, 8, 32, headerSize: 124);

        Assert.True(DibValidator.TryValidate(dib, allowV5Header: true, out _, out _, out _));
        Assert.False(DibValidator.TryValidate(dib, allowV5Header: false, out _, out _, out _));
    }

    [Fact]
    public void Unsupported_compression_is_rejected()
    {
        var ok = DibValidator.TryValidate(BuildDib(16, 8, 24, compression: 4), allowV5Header: false, out _, out _, out var error);

        Assert.False(ok);
        Assert.Contains("compression", error);
    }

    [Fact]
    public void Bitfields_masks_after_a_40_byte_header_count_into_the_minimum_size()
    {
        // A complete 40-byte BITFIELDS DIB carries 3 mask DWORDs between the
        // header and the pixels; stripping them must fail the size check.
        var complete = BuildDib(16, 8, 32, compression: 3, extraAfterHeader: 12);
        var truncated = BuildDib(16, 8, 32, compression: 3);

        Assert.True(DibValidator.TryValidate(complete, allowV5Header: false, out _, out _, out _));
        Assert.False(DibValidator.TryValidate(truncated, allowV5Header: false, out _, out _, out _));
    }

    [Fact]
    public void V5_header_bitfields_masks_live_inside_the_header()
    {
        // The V5 header holds its masks internally (offsets 40-55); a payload
        // with just header + pixels is complete and must pass.
        var dib = BuildDib(16, 8, 32, headerSize: 124, compression: 3);

        Assert.True(DibValidator.TryValidate(dib, allowV5Header: true, out _, out _, out _));
    }

    [Fact]
    public void Unsupported_bit_depth_is_rejected()
    {
        Assert.False(DibValidator.TryValidate(BuildDib(16, 8, 3), allowV5Header: false, out _, out _, out _));
    }

    [Fact]
    public void Pixel_limit_is_enforced()
    {
        // 12000 x 8000 = 96 MP > 80 MP (stride bytes are large; payload check is
        // geometry-based so build the matching size).
        var dib = BuildDib(12000, 8000, 24);

        var ok = DibValidator.TryValidate(dib, allowV5Header: false, out _, out _, out var error);

        Assert.False(ok);
        Assert.Contains("pixel", error);
    }

    [Fact]
    public void Payload_smaller_than_geometry_is_rejected()
    {
        var dib = BuildDib(100, 100, 24);
        var truncated = dib[..200]; // far less than 100*100*3 bytes

        var ok = DibValidator.TryValidate(truncated, allowV5Header: false, out _, out _, out var error);

        Assert.False(ok);
        Assert.Contains("geometry", error);
    }

    [Fact]
    public void Zero_dimensions_are_rejected()
    {
        Assert.False(DibValidator.TryValidate(BuildDib(0, 10, 24), allowV5Header: false, out _, out _, out _));
    }

    [Fact]
    public void Stride_math_does_not_overflow_on_extreme_width()
    {
        // 80,000,000 px wide x 1 px tall at 32 bpp: int32 stride math would
        // overflow to a negative size; the validator must still reject the
        // (necessarily truncated) payload via the geometry check.
        var dib = new byte[40];
        BitConverter.GetBytes(40).CopyTo(dib, 0);
        BitConverter.GetBytes(80_000_000).CopyTo(dib, 4);
        BitConverter.GetBytes(1).CopyTo(dib, 8);
        BitConverter.GetBytes((short)1).CopyTo(dib, 12);
        BitConverter.GetBytes((short)32).CopyTo(dib, 14);
        BitConverter.GetBytes(0).CopyTo(dib, 16); // BI_RGB, biSizeImage = 0

        var ok = DibValidator.TryValidate(dib, allowV5Header: false, out _, out _, out var error);

        Assert.False(ok);
        Assert.Contains("geometry", error);
    }
}
