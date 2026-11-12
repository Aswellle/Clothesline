using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Clothesline.App;
using Clothesline.Core;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>Payload reconstruction for shell drops onto the shelf.</summary>
public class ShelfDropPayloadsTests
{
    [Fact]
    public void File_drop_becomes_a_parsable_hdrop_payload()
    {
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, new[] { @"C:\a\one.txt", @"C:\a\two.mp4" });

        var payloads = ShelfDropPayloads.Build(data);

        var drop = Assert.Single(payloads);
        Assert.Equal(ClipboardFormats.CfHDrop, drop.FormatId);
        Assert.True(FileDropParser.TryParse(drop.Data, out var paths, out var error), error);
        Assert.Equal(new[] { @"C:\a\one.txt", @"C:\a\two.mp4" }, paths);
    }

    [Fact]
    public void Unicode_text_becomes_a_terminated_utf16_payload()
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, "你好 world");

        var payloads = ShelfDropPayloads.Build(data);

        var text = Assert.Single(payloads);
        Assert.Equal(ClipboardFormats.CfUnicodeText, text.FormatId);
        Assert.True(PayloadValidators.TryValidateUnicodeText(text.Data, out var decoded, out _));
        Assert.Equal("你好 world", decoded);
    }

    [Fact]
    public void File_and_text_together_keep_both_formats()
    {
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, new[] { @"C:\a\one.txt" });
        data.SetData(DataFormats.UnicodeText, "attachment");

        var payloads = ShelfDropPayloads.Build(data);

        Assert.Equal(2, payloads.Count);
        Assert.Contains(payloads, p => p.FormatId == ClipboardFormats.CfHDrop);
        Assert.Contains(payloads, p => p.FormatId == ClipboardFormats.CfUnicodeText);
    }

    [Fact]
    public void Bitmap_only_drop_becomes_a_png_payload()
    {
        var data = new DataObject();
        data.SetData(DataFormats.Bitmap, BuildBitmap());

        var payloads = ShelfDropPayloads.Build(data);

        var png = Assert.Single(payloads);
        Assert.Equal("PNG", png.FormatName);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png.Data.Take(4).ToArray());
    }

    [Fact]
    public void Bitmap_is_ignored_when_text_is_present()
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, "text wins");
        data.SetData(DataFormats.Bitmap, BuildBitmap());

        var payloads = ShelfDropPayloads.Build(data);

        Assert.Single(payloads);
        Assert.Equal(ClipboardFormats.CfUnicodeText, payloads[0].FormatId);
    }

    [Fact]
    public void Empty_text_is_not_turned_into_a_payload()
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, string.Empty);

        Assert.Empty(ShelfDropPayloads.Build(data));
    }

    private static BitmapSource BuildBitmap()
    {
        const int width = 4;
        const int height = 4;
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 0x20;
            pixels[i + 1] = 0x80;
            pixels[i + 2] = 0xE0;
            pixels[i + 3] = 0xFF;
        }

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }
}
