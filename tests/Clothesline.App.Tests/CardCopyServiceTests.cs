using System.IO;
using System.Text;
using Clothesline.App;
using Clothesline.Core;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>Clipboard restore outcomes against fake storage (no database, no clipboard).</summary>
public class CardCopyServiceTests
{
    [Fact]
    public async Task CopyToClipboard_sends_every_valid_payload_and_reports_success()
    {
        var text = Format(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", "text.bin");
        var html = Format(500, "HTML Format", "html.bin");
        var repository = new FakeRepository { Entry = EntryWith(text, html) };
        var payloads = new FakePayloadStore()
            .With("text.bin", Encoding.Unicode.GetBytes("hello\0"))
            .With("html.bin", Encoding.UTF8.GetBytes("<b>hello</b>"));
        var writer = new FakeWriter();

        var result = await Service(repository, payloads, writer).CopyToClipboardAsync(repository.Entry!.Id, default);

        Assert.True(result.Succeeded);
        Assert.Equal("已复制到剪贴板", result.Text);
        Assert.NotNull(writer.Snapshot);
        Assert.Equal(2, writer.Snapshot!.Formats.Count);
        Assert.Equal(new byte[] { 0x68, 0x00, 0x65, 0x00 }, writer.Snapshot.Formats[0].Data.Take(4));
    }

    [Fact]
    public async Task CopyToClipboard_reports_a_deleted_card_without_writing()
    {
        var repository = new FakeRepository();
        var writer = new FakeWriter();

        var result = await Service(repository, new FakePayloadStore(), writer).CopyToClipboardAsync(Guid.NewGuid(), default);

        Assert.False(result.Succeeded);
        Assert.Equal("该卡片已被删除", result.Text);
        Assert.Null(writer.Snapshot);
    }

    [Fact]
    public async Task CopyToClipboard_skips_a_corrupt_payload_but_keeps_the_valid_one()
    {
        var text = Format(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", "text.bin");
        var html = Format(500, "HTML Format", "html.bin");
        var repository = new FakeRepository { Entry = EntryWith(text, html) };
        var payloads = new FakePayloadStore(corrupt: "html.bin")
            .With("text.bin", Encoding.Unicode.GetBytes("kept\0"))
            .With("html.bin", Encoding.UTF8.GetBytes("<b>lost</b>"));
        var writer = new FakeWriter();

        var result = await Service(repository, payloads, writer).CopyToClipboardAsync(repository.Entry!.Id, default);

        Assert.True(result.Succeeded);
        var only = Assert.Single(writer.Snapshot!.Formats);
        Assert.Equal(ClipboardFormats.CfUnicodeText, only.FormatId);
    }

    [Fact]
    public async Task CopyToClipboard_fails_when_no_payload_survives_validation()
    {
        var repository = new FakeRepository { Entry = EntryWith(Format(1, "A", "a.bin")) };
        var payloads = new FakePayloadStore(corrupt: "a.bin");
        var writer = new FakeWriter();

        var result = await Service(repository, payloads, writer).CopyToClipboardAsync(repository.Entry!.Id, default);

        Assert.False(result.Succeeded);
        Assert.Equal("原始内容不可用", result.Text);
        Assert.Null(writer.Snapshot);
    }

    [Fact]
    public async Task CopyToClipboard_reports_a_writer_failure()
    {
        var repository = new FakeRepository { Entry = EntryWith(Format(1, "A", "a.bin")) };
        var payloads = new FakePayloadStore().With("a.bin", new byte[] { 1 });
        var writer = new FakeWriter { Success = false };

        var result = await Service(repository, payloads, writer).CopyToClipboardAsync(repository.Entry!.Id, default);

        Assert.False(result.Succeeded);
        Assert.Equal("复制失败", result.Text);
    }

    [Fact]
    public async Task CopyAsPng_writes_the_stored_png_payload()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D };
        var repository = new FakeRepository
        {
            Entry = EntryWith(Format(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", "text.bin"),
                Format(0, "PNG", "image.png")),
        };
        var payloads = new FakePayloadStore()
            .With("text.bin", Encoding.Unicode.GetBytes("ignored\0"))
            .With("image.png", png);
        var writer = new FakeWriter();

        var result = await Service(repository, payloads, writer).CopyAsPngAsync(repository.Entry!.Id, default);

        Assert.True(result.Succeeded);
        Assert.Equal("已复制为 PNG", result.Text);
        var only = Assert.Single(writer.Snapshot!.Formats);
        Assert.Equal("PNG", only.FormatName);
        Assert.Equal(png, only.Data);
    }

    [Fact]
    public async Task CopyAsPng_reports_an_unavailable_image()
    {
        var repository = new FakeRepository();

        var result = await Service(repository, new FakePayloadStore(), new FakeWriter())
            .CopyAsPngAsync(Guid.NewGuid(), default);

        Assert.False(result.Succeeded);
        Assert.Equal("图片不可用", result.Text);
    }

    [Fact]
    public async Task GetText_returns_the_validated_text()
    {
        var repository = new FakeRepository
        {
            Entry = EntryWith(Format(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", "text.bin")),
        };
        var payloads = new FakePayloadStore().With("text.bin", Encoding.Unicode.GetBytes("全文内容\0"));

        var text = await Service(repository, payloads, new FakeWriter())
            .GetTextAsync(repository.Entry!.Id, default);

        Assert.Equal("全文内容", text);
    }

    [Fact]
    public async Task GetText_falls_back_to_the_preview_when_the_payload_is_corrupt()
    {
        var repository = new FakeRepository
        {
            Entry = EntryWith(Format(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", "text.bin")),
        };
        repository.Entry!.PreviewText = "preview fallback";
        var payloads = new FakePayloadStore(corrupt: "text.bin");

        var text = await Service(repository, payloads, new FakeWriter())
            .GetTextAsync(repository.Entry.Id, default);

        Assert.Equal("preview fallback", text);
    }

    private static CardCopyService Service(
        IClipRepository repository, IPayloadStore payloads, IClipboardWriter writer) =>
        new(repository, payloads, writer);

    private static ClipEntry EntryWith(params ClipFormatRecord[] formats) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Text,
        PreviewText = "preview",
        Formats = formats,
    };

    private static ClipFormatRecord Format(int id, string name, string relativePath) =>
        new(id, name, relativePath, 4, "sha");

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

    private sealed class FakeWriter : IClipboardWriter
    {
        public bool Success { get; init; } = true;

        public StoredClipboardSnapshot? Snapshot { get; private set; }

        public Task<ClipboardWriteResult> WriteAsync(
            StoredClipboardSnapshot snapshot, CancellationToken cancellationToken)
        {
            Snapshot = snapshot;
            return Task.FromResult(new ClipboardWriteResult(Success, Success ? null : "fake-failure", 0));
        }

    }
}
