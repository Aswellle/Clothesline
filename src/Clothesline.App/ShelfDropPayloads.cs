using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Clothesline.Core;

namespace Clothesline.App;

/// <summary>
/// Rebuilds clipboard payloads from a shell drop (docs/01 §5: 拖入晾衣绳).
/// Files win, text is kept alongside them, and a bitmap is only encoded when
/// nothing newer-shaped exists. The result feeds the same validated capture
/// pipeline as the clipboard listener.
/// </summary>
public static class ShelfDropPayloads
{
    /// <summary>Must be called on the UI thread: the IDataObject is an STA
    /// OLE object from the Drop event and a dropped BitmapSource is not
    /// frozen, so neither may be touched from a worker thread.</summary>
    public static List<ClipboardPayload> Build(IDataObject data)
    {
        var payloads = new List<ClipboardPayload>();

        try
        {
            if (data.GetDataPresent(DataFormats.FileDrop, true) &&
                data.GetData(DataFormats.FileDrop, true) is string[] files &&
                files.Length > 0)
            {
                payloads.Add(new ClipboardPayload(
                    ClipboardFormats.CfHDrop, "CF_HDROP", FileDropParser.BuildHDrop(files)));
            }

            if (data.GetDataPresent(DataFormats.UnicodeText) &&
                data.GetData(DataFormats.UnicodeText) is string text &&
                text.Length > 0)
            {
                var bytes = System.Text.Encoding.Unicode.GetBytes(text + "\0");
                payloads.Add(new ClipboardPayload(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", bytes));
            }

            if (payloads.Count == 0 && data.GetDataPresent(DataFormats.Bitmap) &&
                data.GetData(DataFormats.Bitmap) is BitmapSource source)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(source));
                using var output = new MemoryStream();
                encoder.Save(output);
                payloads.Add(new ClipboardPayload(0, "PNG", output.ToArray()));
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // Partial extraction is fine; the validated pipeline handles the rest.
        }

        return payloads;
    }
}
