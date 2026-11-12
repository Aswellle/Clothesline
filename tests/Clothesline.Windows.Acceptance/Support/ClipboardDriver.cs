using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Clothesline.Windows.Acceptance;

/// <summary>
/// Direct Win32 clipboard driver used to place fixtures on the real clipboard
/// and read results back. Only used by opt-in real-clipboard acceptance tests.
/// </summary>
internal static class ClipboardDriver
{
    private const uint CF_UNICODETEXT = 13;
    private const uint CF_DIB = 8;
    private const uint CF_DIBV5 = 17;
    private const uint CF_HDROP = 15;
    private const uint GMEM_MOVEABLE = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint uFormat);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterClipboardFormatW(string lpszFormat);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetClipboardFormatNameW(uint format, StringBuilder lpString, int cchMaxCount);

    [DllImport("user32.dll")]
    private static extern uint EnumClipboardFormats(uint format);

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint uFlags, nuint dwBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nuint GlobalSize(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);

    public static uint Sequence => GetClipboardSequenceNumber();

    public static uint RegisterFormat(string name) => RegisterClipboardFormatW(name);

    /// <summary>Places the given (format id, payload) pairs on the clipboard atomically.</summary>
    public static void Set(params (uint FormatId, byte[] Data)[] formats) => SetWithOwner(IntPtr.Zero, formats);

    public static void SetWithOwner(IntPtr owner, params (uint FormatId, byte[] Data)[] formats)
    {
        // Another process may briefly hold the clipboard; retry the whole
        // open/empty/allocate/set sequence a bounded number of times.
        for (var attempt = 0; attempt < 12; attempt++)
        {
            if (!OpenClipboardWithRetry(owner))
            {
                Thread.Sleep(30 + (attempt * 20));
                continue;
            }

            var allocated = new List<IntPtr>();
            try
            {
                if (!EmptyClipboard())
                {
                    Thread.Sleep(30 + (attempt * 20));
                    continue;
                }

                foreach (var (formatId, data) in formats)
                {
                    var handle = GlobalAlloc(GMEM_MOVEABLE, (nuint)Math.Max(data.Length, 1));
                    if (handle == IntPtr.Zero)
                    {
                        throw new InvalidOperationException("GlobalAlloc failed.");
                    }

                    var ptr = GlobalLock(handle);
                    if (ptr == IntPtr.Zero)
                    {
                        GlobalFree(handle);
                        throw new InvalidOperationException("GlobalLock failed.");
                    }

                    try
                    {
                        Marshal.Copy(data, 0, ptr, data.Length);
                    }
                    finally
                    {
                        GlobalUnlock(handle);
                    }

                    allocated.Add(handle);
                }

                var allSet = true;
                for (var i = 0; i < formats.Length; i++)
                {
                    if (SetClipboardData(formats[i].FormatId, allocated[i]) == IntPtr.Zero)
                    {
                        allSet = false;
                        break;
                    }

                    allocated[i] = IntPtr.Zero; // system owns it now
                }

                if (allSet)
                {
                    return;
                }

                Thread.Sleep(30 + (attempt * 20));
            }
            finally
            {
                foreach (var handle in allocated)
                {
                    if (handle != IntPtr.Zero)
                    {
                        GlobalFree(handle);
                    }
                }

                CloseClipboard();
            }
        }

        throw new InvalidOperationException("Could not place test content on the clipboard after retries.");
    }

    public static void SetText(string text) =>
        Set((CF_UNICODETEXT, Encoding.Unicode.GetBytes(text + "\0")));

    public static void SetUrl(string url) =>
        Set(
            (CF_UNICODETEXT, Encoding.Unicode.GetBytes(url + "\0")),
            (RegisterFormat("UniformResourceLocatorW"), Encoding.Unicode.GetBytes(url + "\0")));

    public static void SetHDrop(params string[] paths)
    {
        var list = new List<string>(paths);
        Set((CF_HDROP, BuildHDrop(list)));
    }

    /// <summary>Places text and an image together, as many rich apps do.</summary>
    public static void SetTextAndPng(string text, byte[] png) =>
        Set(
            (CF_UNICODETEXT, Encoding.Unicode.GetBytes(text + "\0")),
            (RegisterFormat("PNG"), png));

    /// <summary>Places text and a file drop together, as drag-copy can.</summary>
    public static void SetTextAndHDrop(string text, params string[] paths) =>
        Set(
            (CF_UNICODETEXT, Encoding.Unicode.GetBytes(text + "\0")),
            (CF_HDROP, BuildHDrop(new List<string>(paths))));

    /// <summary>Places text, an image and a file drop together — the richest clipboard some editors produce.</summary>
    public static void SetTextPngAndHDrop(string text, byte[] png, params string[] paths) =>
        Set(
            (CF_UNICODETEXT, Encoding.Unicode.GetBytes(text + "\0")),
            (RegisterFormat("PNG"), png),
            (CF_HDROP, BuildHDrop(new List<string>(paths))));

    public static void SetPng(byte[] png) =>
        Set((RegisterFormat("PNG"), png));

    public static void SetDib(byte[] dib) => Set((CF_DIB, dib));

    public static void SetDibV5(byte[] dibV5) => Set((CF_DIBV5, dibV5));

    public static void SetFormatOnly(string formatName, byte[] payload) =>
        Set((RegisterFormat(formatName), payload));

    public static void SetTextPlus(string text, params (string Name, byte[] Data)[] extra)
    {
        var all = new List<(uint, byte[])>
        {
            (CF_UNICODETEXT, Encoding.Unicode.GetBytes(text + "\0")),
        };
        all.AddRange(extra.Select(e => (RegisterFormat(e.Name), e.Data)));
        Set(all.ToArray());
    }

    /// <summary>Reads raw bytes for a format; null when absent.</summary>
    public static byte[]? TryGetFormat(uint formatId)
    {
        if (!OpenClipboardWithRetry(IntPtr.Zero))
        {
            return null;
        }

        try
        {
            var handle = GetClipboardData(formatId);
            if (handle == IntPtr.Zero)
            {
                return null;
            }

            var size = (long)GlobalSize(handle);
            if (size <= 0)
            {
                return null;
            }

            var ptr = GlobalLock(handle);
            if (ptr == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var buffer = new byte[size];
                Marshal.Copy(ptr, buffer, 0, (int)size);
                return buffer;
            }
            finally
            {
                GlobalUnlock(handle);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    public static string? TryGetText(uint formatId = CF_UNICODETEXT)
    {
        var bytes = TryGetFormat(formatId);
        if (bytes is null)
        {
            return null;
        }

        var text = Encoding.Unicode.GetString(bytes);
        var nul = text.IndexOf('\0');
        return nul >= 0 ? text[..nul] : text;
    }

    public static bool HasFormat(string name)
    {
        var id = RegisterFormat(name); // same id if the format already exists
        return TryGetFormat(id) is not null;
    }

    public static IReadOnlyList<uint> EnumerateFormats()
    {
        var list = new List<uint>();
        if (!OpenClipboardWithRetry(IntPtr.Zero))
        {
            return list;
        }

        try
        {
            var id = EnumClipboardFormats(0);
            while (id != 0)
            {
                list.Add(id);
                id = EnumClipboardFormats(id);
            }
        }
        finally
        {
            CloseClipboard();
        }

        return list;
    }

    public static string FormatName(uint id)
    {
        var sb = new StringBuilder(256);
        return GetClipboardFormatNameW(id, sb, sb.Capacity) > 0 ? sb.ToString() : $"standard:{id}";
    }

    public static byte[] BuildHDrop(IReadOnlyList<string> paths)
    {
        var byteCount = 20;
        foreach (var path in paths)
        {
            byteCount += Encoding.Unicode.GetByteCount(path) + 2;
        }

        byteCount += 2;
        var buffer = new byte[byteCount];
        BitConverter.GetBytes(20).CopyTo(buffer, 0);
        BitConverter.GetBytes(1).CopyTo(buffer, 16); // fWide

        var pos = 20;
        foreach (var path in paths)
        {
            pos += Encoding.Unicode.GetBytes(path, buffer.AsSpan(pos));
            pos += 2;
        }

        return buffer;
    }

    public static byte[] BuildDib(int width, int height, ushort bitCount, bool v5 = false)
    {
        var headerSize = v5 ? 124 : 40;
        var stride = ((width * (long)bitCount + 31) / 32) * 4;
        var pixelBytes = (int)Math.Min(stride * height, 32 * 1024 * 1024);
        var buffer = new byte[headerSize + pixelBytes];
        BitConverter.GetBytes(headerSize).CopyTo(buffer, 0);
        BitConverter.GetBytes(width).CopyTo(buffer, 4);
        BitConverter.GetBytes(height).CopyTo(buffer, 8);
        BitConverter.GetBytes((short)1).CopyTo(buffer, 12);
        BitConverter.GetBytes(bitCount).CopyTo(buffer, 14);
        BitConverter.GetBytes(0).CopyTo(buffer, 16); // BI_RGB
        BitConverter.GetBytes(pixelBytes).CopyTo(buffer, 20);

        // A deterministic gradient so thumbnails are non-degenerate.
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = headerSize + (int)(y * stride) + x * (bitCount / 8);
                if (offset + 3 <= buffer.Length)
                {
                    buffer[offset] = (byte)(x * 7);
                    buffer[offset + 1] = (byte)(y * 5);
                    buffer[offset + 2] = 128;
                }
            }
        }

        return buffer;
    }

    public static byte[] BuildPng(int width, int height)
    {
        // Minimal valid 1-bit PNG via WPF encoder would need PresentationCore;
        // build a tiny RGBA PNG by hand instead (IHDR + IDAT with stored blocks).
        using var raw = new MemoryStream();
        for (var y = 0; y < height; y++)
        {
            raw.WriteByte(0); // filter none
            for (var x = 0; x < width; x++)
            {
                raw.WriteByte((byte)(x * 9));
                raw.WriteByte((byte)(y * 7));
                raw.WriteByte(180);
                raw.WriteByte(255);
            }
        }

        var compressed = Deflate(raw.ToArray());
        using var png = new MemoryStream();
        png.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        WriteChunk(png, "IHDR", BuildIhdr(width, height));
        WriteChunk(png, "IDAT", compressed);
        WriteChunk(png, "IEND", Array.Empty<byte>());
        return png.ToArray();
    }

    private static byte[] BuildIhdr(int width, int height)
    {
        var ihdr = new byte[13];
        ihdr[0] = (byte)(width >> 24);
        ihdr[1] = (byte)(width >> 16);
        ihdr[2] = (byte)(width >> 8);
        ihdr[3] = (byte)width;
        ihdr[4] = (byte)(height >> 24);
        ihdr[5] = (byte)(height >> 16);
        ihdr[6] = (byte)(height >> 8);
        ihdr[7] = (byte)height;
        ihdr[8] = 8;  // bit depth
        ihdr[9] = 6;  // RGBA
        return ihdr;
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var length = data.Length;
        stream.Write(new[]
        {
            (byte)(length >> 24), (byte)(length >> 16), (byte)(length >> 8), (byte)length,
        });
        var typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        var crc = Crc32(typeBytes.Concat(data).ToArray());
        stream.Write(new[]
        {
            (byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc,
        });
    }

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }

    private static bool OpenClipboardWithRetry(IntPtr owner)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            if (OpenClipboard(owner))
            {
                return true;
            }

            Thread.Sleep(20 * (attempt + 1));
        }

        return false;
    }
}
