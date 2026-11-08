using System.Buffers.Binary;
using System.Text;

namespace Clothesline.Core;

/// <summary>
/// Parses CF_HDROP (DROPFILES) payloads. Only wide (UTF-16) path lists are
/// accepted; paths are never followed, read or validated against the file system.
/// Limits: at most 100 paths, each at most 4096 chars.
/// </summary>
public static class FileDropParser
{
    public const int DropFilesHeaderSize = 20; // pFiles(4) + POINT(8) + fNC(4) + fWide(4)

    public static bool TryParse(ReadOnlySpan<byte> payload, out string[] paths, out string? error)
    {
        paths = Array.Empty<string>();
        error = null;

        if (payload.Length < DropFilesHeaderSize)
        {
            error = "dropfiles header too short";
            return false;
        }

        var fileOffset = BinaryPrimitives.ReadInt32LittleEndian(payload);
        var fWide = BinaryPrimitives.ReadInt32LittleEndian(payload[16..]);

        if (fileOffset < DropFilesHeaderSize || fileOffset >= payload.Length)
        {
            error = "dropfiles file offset out of range";
            return false;
        }

        if (fWide == 0)
        {
            error = "ansi hdrop not supported";
            return false;
        }

        var data = payload[fileOffset..];
        var list = new List<string>(ClipboardFormats.MaxFilePaths);

        var i = 0;
        while (i + 1 < data.Length && list.Count <= ClipboardFormats.MaxFilePaths)
        {
            // Detect double-NUL terminator.
            if (data[i] == 0 && data[i + 1] == 0)
            {
                break;
            }

            var start = i;
            while (i + 1 < data.Length && !(data[i] == 0 && data[i + 1] == 0))
            {
                i += 2;
            }

            if (i + 1 >= data.Length)
            {
                error = "unterminated path list";
                return false;
            }

            var charCount = (i - start) / 2;
            if (charCount > ClipboardFormats.MaxFilePathChars)
            {
                error = "path exceeds max length";
                return false;
            }

            var chars = new char[charCount];
            for (var c = 0; c < charCount; c++)
            {
                chars[c] = (char)(data[start + c * 2] | (data[start + c * 2 + 1] << 8));
            }

            var path = new string(chars);
            if (path.Length > 0)
            {
                list.Add(path);
            }

            i += 2; // skip the NUL pair of this path
        }

        if (list.Count > ClipboardFormats.MaxFilePaths)
        {
            error = "too many paths";
            return false;
        }

        if (list.Count == 0)
        {
            error = "empty path list";
            return false;
        }

        paths = list.ToArray();
        return true;
    }

    /// <summary>
    /// Builds a DROPFILES/CF_HDROP payload from paths (wide, double-NUL
    /// terminated). Used for write-back of Files cards.
    /// </summary>
    public static byte[] BuildHDrop(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || paths.Count > ClipboardFormats.MaxFilePaths)
        {
            throw new ArgumentOutOfRangeException(nameof(paths));
        }

        var byteCount = DropFilesHeaderSize;
        foreach (var path in paths)
        {
            if (path.Length > ClipboardFormats.MaxFilePathChars)
            {
                throw new ArgumentOutOfRangeException(nameof(paths), "path exceeds max length");
            }

            byteCount += Encoding.Unicode.GetByteCount(path) + 2;
        }

        byteCount += 2; // final double NUL

        var buffer = new byte[byteCount];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, DropFilesHeaderSize); // pFiles
        // POINT (0,0), fNC = 0
        // NOTE: byte[] with a Range indexer copies (GetSubArray); write via AsSpan.
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(16), 1); // fWide = 1

        var position = DropFilesHeaderSize;
        foreach (var path in paths)
        {
            var written = Encoding.Unicode.GetBytes(path, buffer.AsSpan(position));
            position += written;
            buffer[position] = 0;
            buffer[position + 1] = 0;
            position += 2;
        }

        // Final double NUL (already zero-initialized).
        return buffer;
    }
}
