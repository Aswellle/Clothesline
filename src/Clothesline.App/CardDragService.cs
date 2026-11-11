using System.Collections.Specialized;
using System.IO;
using System.Windows;
using Clothesline.App.ViewModels;
using Clothesline.Core;
using Clothesline.Storage;
using System.Windows.Media.Imaging;

namespace Clothesline.App;

/// <summary>
/// Builds OLE drag data objects for card drag-out (docs/00 §5.2 P1):
/// text/link → UnicodeText; files → CF_HDROP of existing paths (text fallback
/// when none exist); images → temporary PNG file in the app's drag directory.
/// </summary>
public sealed class CardDragService
{
    private const string DragDirectoryName = "ClotheslineDrag";
    private static readonly TimeSpan DragFileMaxAge = TimeSpan.FromHours(24);

    private readonly ClipRepository _repository;
    private readonly PayloadStore _payloads;

    public CardDragService(ClipRepository repository, PayloadStore payloads)
    {
        _repository = repository;
        _payloads = payloads;
    }

    /// <summary>Removes stale temporary drag files (docs/00 §5.5 H: 按期限清理).</summary>
    public static void CleanupDragDirectory()
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), DragDirectoryName);
            if (!Directory.Exists(dir))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(dir))
            {
                var age = DateTimeOffset.UtcNow - File.GetLastWriteTimeUtc(file);
                if (age > DragFileMaxAge)
                {
                    File.Delete(file);
                }
            }
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Builds the drag data object; null when nothing draggable remains.</summary>
    public async Task<DataObject?> BuildDragDataAsync(ClipCardViewModel card, CancellationToken cancellationToken)
    {
        return await Task.Run(() => BuildCore(card, cancellationToken), cancellationToken);
    }

    private DataObject? BuildCore(ClipCardViewModel card, CancellationToken cancellationToken)
    {
        var entry = _repository.GetById(card.Id);
        if (entry is null)
        {
            return null;
        }

        try
        {
            return card.Kind switch
            {
                ClipKind.Text or ClipKind.Link => BuildText(entry, cancellationToken),
                ClipKind.Files => BuildFiles(entry, cancellationToken),
                ClipKind.Image => BuildImage(entry, cancellationToken),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    private DataObject? BuildText(ClipEntry entry, CancellationToken cancellationToken)
    {
        var text = LoadText(entry, cancellationToken);
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text);
        return data;
    }

    private DataObject? BuildFiles(ClipEntry entry, CancellationToken cancellationToken)
    {
        if (entry.FileListJson is null)
        {
            return null;
        }

        var paths = System.Text.Json.JsonSerializer.Deserialize<string[]>(entry.FileListJson);
        if (paths is null || paths.Length == 0)
        {
            return null;
        }

        var existing = paths.Where(File.Exists).ToList();
        if (existing.Count == 0)
        {
            // Files vanished: drag the recorded paths as text (docs/04 §5: 不自动删除历史).
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, string.Join(Environment.NewLine, paths));
            return data;
        }

        var list = new StringCollection();
        foreach (var path in existing)
        {
            list.Add(path);
        }

        var drop = new DataObject();
        drop.SetFileDropList(list);
        return drop;
    }

    private DataObject? BuildImage(ClipEntry entry, CancellationToken cancellationToken)
    {
        foreach (var format in entry.Formats)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!_payloads.ValidatePayload(format.RelativePath, format.ByteLength, format.Sha256))
            {
                continue;
            }

            var bytes = _payloads.ReadPayload(format.RelativePath);
            var pngBytes = format.FormatId is ClipboardFormats.CfDib or ClipboardFormats.CfDibV5
                ? ConvertDibToPng(bytes)
                : bytes;

            if (pngBytes is null)
            {
                continue;
            }

            var dir = Path.Combine(Path.GetTempPath(), DragDirectoryName);
            Directory.CreateDirectory(dir);
            var tempFile = Path.Combine(dir, BuildImageFileName(entry.LastCopiedAtUtcMs, entry.Id));
            // Reuse an existing export when the bytes have not changed so a
            // repeated drag does not rewrite the file under a chat upload.
            if (!File.Exists(tempFile) || new FileInfo(tempFile).Length != pngBytes.Length)
            {
                File.WriteAllBytes(tempFile, pngBytes);
            }

            var drop = new DataObject();
            // File drop list: chat windows and file managers accept the image
            // as a media file; the bitmap format covers paste-style targets
            // such as Paint or rich editors that want pixels, not files.
            var list = new StringCollection { tempFile };
            drop.SetFileDropList(list);
            try
            {
                var image = new BitmapImage();
                using var stream = new MemoryStream(pngBytes);
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                drop.SetImage(image);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException)
            {
                // File drop alone stays available when the bitmap decode fails.
            }

            return drop;
        }

        return null;
    }

    /// <summary>Friendly export name: 图片_yyyyMMdd_HHmmss.png (id disambiguates).</summary>
    public static string BuildImageFileName(long capturedAtUtcMs, Guid id) =>
        $"图片_{DateTimeOffset.FromUnixTimeMilliseconds(capturedAtUtcMs).ToLocalTime():yyyyMMdd_HHmmss}_{id.ToString("N")[..4]}.png";

    private string? LoadText(ClipEntry entry, CancellationToken cancellationToken)
    {
        foreach (var format in entry.Formats)
        {
            if (format.FormatId != ClipboardFormats.CfUnicodeText)
            {
                continue;
            }

            if (!_payloads.ValidatePayload(format.RelativePath, format.ByteLength, format.Sha256))
            {
                continue;
            }

            if (PayloadValidators.TryValidateUnicodeText(_payloads.ReadPayload(format.RelativePath), out var text, out _) &&
                !string.IsNullOrEmpty(text))
            {
                return text;
            }
        }

        return entry.PreviewText;
    }

    /// <summary>Converts a CF_DIB/CF_DIBV5 payload to PNG bytes (shared with copy-as-PNG and preview).</summary>
    public static byte[]? ConvertDibToPng(byte[] dib)
    {
        try
        {
            if (dib.Length < 40)
            {
                return null;
            }

            var headerSize = BitConverter.ToInt32(dib, 0);
            var bitCount = BitConverter.ToUInt16(dib, 14);
            var compression = BitConverter.ToInt32(dib, 16);
            var paletteEntries = compression == 3 ? 3 : bitCount <= 8 ? (1 << bitCount) : 0;
            var colorsUsed = compression == 3 ? 3u : BitConverter.ToUInt32(dib, 32);
            if (colorsUsed > 0 && bitCount <= 8 && compression == 0)
            {
                paletteEntries = (int)Math.Min(colorsUsed, 1u << bitCount);
            }

            var offset = 14 + headerSize + paletteEntries * 4;
            var bmp = new byte[14 + dib.Length];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            BitConverter.GetBytes(bmp.Length).CopyTo(bmp, 2);
            BitConverter.GetBytes(offset).CopyTo(bmp, 10);
            dib.CopyTo(bmp, 14);

            var image = new BitmapImage();
            using (var stream = new MemoryStream(bmp))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
            }

            image.Freeze();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var output = new MemoryStream();
            encoder.Save(output);
            return output.ToArray();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
