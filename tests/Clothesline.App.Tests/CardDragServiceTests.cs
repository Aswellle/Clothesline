using System.IO;
using System.Text;
using System.Windows;
using Clothesline.App;
using Clothesline.App.ViewModels;
using Clothesline.Core;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>Drag-out payloads for every card kind, over fake storage.</summary>
public class CardDragServiceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(
        Path.GetTempPath(), "clothesline-drag-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task Text_drag_carries_unicode_text()
    {
        var entry = TextEntry("拖拽文本");
        var store = new FakePayloadStore().With(TextPath, Encoding.Unicode.GetBytes("拖拽文本\0"));
        var service = Service(new FakeRepository { Entry = entry }, store);

        var data = await service.BuildDragDataAsync(CardFor(entry), default);

        Assert.NotNull(data);
        Assert.Equal("拖拽文本", data!.GetData(DataFormats.UnicodeText));
    }

    [Fact]
    public async Task Colour_drag_carries_the_original_token()
    {
        var entry = TextEntry("#2f6299");
        entry.Kind = ClipKind.Color;
        entry.DisplayTitle = "#2F6299";
        var store = new FakePayloadStore().With(TextPath, Encoding.Unicode.GetBytes("#2f6299\0"));
        var service = Service(new FakeRepository { Entry = entry }, store);

        var data = await service.BuildDragDataAsync(CardFor(entry), default);

        Assert.NotNull(data);
        Assert.Equal("#2f6299", data!.GetData(DataFormats.UnicodeText));
    }

    [Fact]
    public async Task Text_drag_falls_back_to_the_preview_when_the_payload_is_corrupt()
    {
        var entry = TextEntry("正文内容");
        entry.PreviewText = "preview fallback";
        var store = new FakePayloadStore(corrupt: TextPath).With(TextPath, Encoding.Unicode.GetBytes("正文内容\0"));
        var service = Service(new FakeRepository { Entry = entry }, store);

        var data = await service.BuildDragDataAsync(CardFor(entry), default);

        Assert.NotNull(data);
        Assert.Equal("preview fallback", data!.GetData(DataFormats.UnicodeText));
    }

    [Fact]
    public async Task Files_drag_carries_existing_paths_as_a_file_drop()
    {
        Directory.CreateDirectory(_tempDir);
        var one = Path.Combine(_tempDir, "one.txt");
        var two = Path.Combine(_tempDir, "two.mp4");
        File.WriteAllText(one, "one");
        File.WriteAllText(two, "two");
        var entry = FilesEntry(one, two);
        var service = Service(new FakeRepository { Entry = entry }, new FakePayloadStore());

        var data = await service.BuildDragDataAsync(CardFor(entry), default);

        Assert.NotNull(data);
        Assert.True(data!.GetDataPresent(DataFormats.FileDrop));
        var paths = Assert.IsType<string[]>(data.GetData(DataFormats.FileDrop));
        Assert.Equal(new[] { one, two }, paths);
    }

    [Fact]
    public async Task Files_drag_falls_back_to_text_when_every_path_vanished()
    {
        var entry = FilesEntry(@"C:\gone\a.txt", @"C:\gone\b.pdf");
        var service = Service(new FakeRepository { Entry = entry }, new FakePayloadStore());

        var data = await service.BuildDragDataAsync(CardFor(entry), default);

        Assert.NotNull(data);
        Assert.False(data!.GetDataPresent(DataFormats.FileDrop));
        var text = Assert.IsType<string>(data.GetData(DataFormats.UnicodeText));
        Assert.Contains("a.txt", text);
        Assert.Contains("b.pdf", text);
    }

    [Fact]
    public async Task Image_drag_writes_a_friendly_png_and_carries_pixels()
    {
        var png = BuildPng();
        const string path = "payload\\image.png";
        var entry = ImageEntry(path, png);
        var store = new FakePayloadStore().With(path, png);
        var service = Service(new FakeRepository { Entry = entry }, store);

        var data = await service.BuildDragDataAsync(CardFor(entry), default);

        Assert.NotNull(data);
        Assert.True(data!.GetDataPresent(DataFormats.FileDrop));
        var paths = Assert.IsType<string[]>(data.GetData(DataFormats.FileDrop));
        var file = Assert.Single(paths);
        Assert.StartsWith("图片_", Path.GetFileName(file));
        Assert.EndsWith(".png", file);
        Assert.Equal(png, await File.ReadAllBytesAsync(file));
        Assert.True(data.GetDataPresent(DataFormats.Bitmap));
    }

    [Fact]
    public async Task Image_drag_reports_null_when_no_payload_survives_validation()
    {
        const string path = "payload\\image.png";
        var entry = ImageEntry(path, BuildPng());
        var store = new FakePayloadStore(corrupt: path).With(path, BuildPng());
        var service = Service(new FakeRepository { Entry = entry }, store);

        var data = await service.BuildDragDataAsync(CardFor(entry), default);

        Assert.Null(data);
    }

    [Fact]
    public async Task A_missing_entry_yields_no_drag()
    {
        var entry = TextEntry("lost");
        var service = Service(new FakeRepository(), new FakePayloadStore());

        var data = await service.BuildDragDataAsync(CardFor(entry), default);

        Assert.Null(data);
    }

    private const string TextPath = "payload\\text.bin";

    private static CardDragService Service(FakeRepository repository, FakePayloadStore payloads) =>
        new(repository, payloads);

    private static ClipCardViewModel CardFor(ClipEntry entry) => new(entry, null, true);

    private static ClipEntry TextEntry(string text) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Text,
        PreviewText = text,
        Formats = new[]
        {
            new ClipFormatRecord(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", TextPath,
                Encoding.Unicode.GetByteCount(text + "\0"), "sha"),
        },
    };

    private static ClipEntry FilesEntry(params string[] paths) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Files,
        PreviewText = paths[0],
        FileListJson = System.Text.Json.JsonSerializer.Serialize(paths),
    };

    private static ClipEntry ImageEntry(string relativePath, byte[] bytes) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Image,
        Formats = new[]
        {
            new ClipFormatRecord(0, "PNG", relativePath, bytes.Length, "sha"),
        },
    };

    private static byte[] BuildPng()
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

        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(
            width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, width * 4);
        bitmap.Freeze();
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    private sealed class FakeRepository : IClipRepository
    {
        public ClipEntry? Entry { get; set; }

        public ClipEntry? GetById(Guid id) => Entry;

        public void InsertWithFormats(ClipEntry entry) => throw new NotSupportedException();

        public Guid UpsertByFingerprint(ClipEntry entry) => throw new NotSupportedException();

        public ClipEntry? FindByFingerprint(string fingerprint) => throw new NotSupportedException();

        public IReadOnlyList<ClipEntry> GetRecent(int limit) => throw new NotSupportedException();

        public IReadOnlyList<ClipEntry> GetAll() => throw new NotSupportedException();

        public void SetPinned(Guid id, bool pinned) => throw new NotSupportedException();

        public (IReadOnlyList<string> Paths, string? ThumbnailPath) Delete(Guid id) =>
            throw new NotSupportedException();

        public (int PayloadCount, IReadOnlyList<string> PayloadPaths, IReadOnlyList<string> ThumbnailPaths) ClearUnpinned() =>
            throw new NotSupportedException();

        public IReadOnlyList<(Guid Id, IReadOnlyList<string> Paths, string? ThumbnailPath)> ApplyRetention(
            RetentionOptions options) => throw new NotSupportedException();

        public IReadOnlySet<Guid> GetAllIds() => throw new NotSupportedException();

                public long GetTotalPayloadBytes() => throw new NotSupportedException();

        public void SetOcrText(Guid id, string? ocrText) => throw new NotSupportedException();

        public bool IsThumbnailReferenced(string? thumbnailRelativePath) => throw new NotSupportedException();
    }

    private sealed class FakePayloadStore : IPayloadStore
    {
        private readonly Dictionary<string, byte[]> _bytes = new(StringComparer.Ordinal);
        private readonly string? _corrupt;

        public FakePayloadStore(string? corrupt = null)
        {
            _corrupt = corrupt;
        }

        public FakePayloadStore With(string relativePath, byte[] bytes)
        {
            _bytes[relativePath] = bytes;
            return this;
        }

        public byte[] ReadPayload(string relativePath) =>
            _bytes.TryGetValue(relativePath, out var bytes) ? bytes : throw new FileNotFoundException(relativePath);

        public bool ValidatePayload(string relativePath, long expectedLength, string expectedSha256) =>
            relativePath != _corrupt && _bytes.ContainsKey(relativePath);

        public IReadOnlyList<StagedFormat> StagePayloads(
            Guid clipId, IReadOnlyList<(int FormatId, string FormatName, byte[] Payload)> formats) =>
            throw new NotSupportedException();

        public void PromoteStaging(Guid clipId) => throw new NotSupportedException();

        public void AbortStaging(Guid clipId) => throw new NotSupportedException();

        public void DeletePayloads(Guid clipId) => throw new NotSupportedException();

        public void DeleteThumbnail(string? relativePath) => throw new NotSupportedException();
        public void DeletePayloadFile(string relativePath) => throw new NotSupportedException();

        public bool PayloadFileExists(string relativePath, long expectedLength) => throw new NotSupportedException();

        public string? ResolveThumbnailFullPath(string? relativePath) => throw new NotSupportedException();

        public void CleanupOrphans(
            IReadOnlySet<Guid> knownClipIds,
            IReadOnlySet<string>? referencedThumbnails = null,
            Action<string>? onRemoved = null) => throw new NotSupportedException();
    }
}
