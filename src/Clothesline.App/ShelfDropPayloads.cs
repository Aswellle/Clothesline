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
    /// <summary>Everything one drop yielded: the payloads built on the UI
    /// thread, plus a frozen bitmap still awaiting its PNG encode.</summary>
    public sealed record DropExtract(List<ClipboardPayload> Payloads, BitmapSource? FrozenBitmap)
    {
        public bool IsEmpty => Payloads.Count == 0 && FrozenBitmap is null;
    }

    /// <summary>
    /// Must be called on the UI thread: the IDataObject is an STA OLE object
    /// from the Drop event and its bitmap is not frozen until this method
    /// freezes it. The bitmap is NOT encoded here — that runs on a worker
    /// (see <see cref="CompleteBitmapPayloads"/>), so a big drop cannot stall
    /// the UI with a full PNG encode.
    /// </summary>
    public static DropExtract Extract(IDataObject data)
    {
        var payloads = new List<ClipboardPayload>();
        BitmapSource? frozen = null;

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
                // Freezing here (UI thread, which owns the object) makes the
                // pixels immutable, so the worker-side encode below is safe.
                source.Freeze();
                frozen = source;
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // Partial extraction is fine; the validated pipeline handles the rest.
        }

        return new DropExtract(payloads, frozen);
    }

    /// <summary>Encodes a frozen dropped bitmap into the PNG payload when the
    /// drop carried nothing newer-shaped. Safe on any thread — the source is
    /// frozen by <see cref="Extract"/>. Encode failures simply leave the drop
    /// empty, which the ingestion reports as an unrecognised drop.</summary>
    public static void CompleteBitmapPayloads(DropExtract extract)
    {
        if (extract.FrozenBitmap is null || extract.Payloads.Count > 0)
        {
            return;
        }

        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(extract.FrozenBitmap));
            using var output = new MemoryStream();
            encoder.Save(output);
            extract.Payloads.Add(new ClipboardPayload(0, "PNG", output.ToArray()));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            // The validated pipeline treats an empty payload set as "nothing
            // recognisable"; same honest outcome as a failed extraction.
        }
    }

    /// <summary>Extract + bitmap completion in one call (synchronous, UI thread).
    /// Kept for tests and any caller that is not on a UI thread budget.</summary>
    public static List<ClipboardPayload> Build(IDataObject data)
    {
        var extract = Extract(data);
        CompleteBitmapPayloads(extract);
        return extract.Payloads;
    }
}
