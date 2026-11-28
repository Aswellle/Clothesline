using Clothesline.App;
using Clothesline.Core;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>OCR worker gating and result handling without the native engine.</summary>
public class ImageOcrWorkerTests
{
    private sealed class FakeOcr : IOcrProvider
    {
        public bool IsAvailable { get; init; } = true;
        public int Calls { get; private set; }
        public OcrRecognition? Result { get; init; } = new("识别出的文字", "paddle-local");

        public Task<OcrRecognition?> RecognizeAsync(byte[] pngBytes, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeRepository : IClipRepository
    {
        public ClipEntry? Entry { get; set; }
        public string? StoredOcr { get; private set; }
        public List<ClipEntry> All { get; } = new();

        public ClipEntry? GetById(Guid id) => Entry;

        // Mirrors the real repository: the stored text is visible on the entry,
        // so a re-enqueued id is skipped by the worker's own guard.
        public void SetOcrText(Guid id, string? ocrText)
        {
            StoredOcr = ocrText;
            if (Entry is not null)
            {
                Entry.OcrText = ocrText;
            }
        }

        public bool IsThumbnailReferenced(string? thumbnailRelativePath) => throw new NotSupportedException();
        public void InsertWithFormats(ClipEntry entry) => throw new NotSupportedException();
        public Guid UpsertByFingerprint(ClipEntry entry) => throw new NotSupportedException();
        public ClipEntry? FindByFingerprint(string fingerprint) => throw new NotSupportedException();
        public IReadOnlyList<ClipEntry> GetRecent(int limit) => throw new NotSupportedException();
        public IReadOnlyList<ClipEntry> GetAll() => All;
        public void SetPinned(Guid id, bool pinned) => throw new NotSupportedException();
        public (IReadOnlyList<string> Paths, string? ThumbnailPath) Delete(Guid id) => throw new NotSupportedException();
        public (int PayloadCount, IReadOnlyList<string> PayloadPaths, IReadOnlyList<string> ThumbnailPaths) ClearUnpinned() => throw new NotSupportedException();
        public IReadOnlyList<(Guid Id, IReadOnlyList<string> Paths, string? ThumbnailPath)> ApplyRetention(RetentionOptions options) => throw new NotSupportedException();
        public IReadOnlySet<Guid> GetAllIds() => throw new NotSupportedException();
        public long GetTotalPayloadBytes() => throw new NotSupportedException();
    }

    private sealed class FakePayloadStore : IPayloadStore
    {
        public byte[] Png { get; init; } = { 0x89, 0x50, 0x4E, 0x47 };
        public byte[] ReadPayload(string relativePath) => Png;
        public bool ValidatePayload(string relativePath, long expectedLength, string expectedSha256) => true;
        public IReadOnlyList<StagedFormat> StagePayloads(Guid clipId, IReadOnlyList<(int FormatId, string FormatName, byte[] Payload)> formats) => throw new NotSupportedException();
        public void PromoteStaging(Guid clipId) => throw new NotSupportedException();
        public void AbortStaging(Guid clipId) => throw new NotSupportedException();
        public void DeletePayloads(Guid clipId) => throw new NotSupportedException();
        public void DeleteThumbnail(string? relativePath) => throw new NotSupportedException();
        public void DeletePayloadFile(string relativePath) => throw new NotSupportedException();
        public bool PayloadFileExists(string relativePath, long expectedLength) => throw new NotSupportedException();
        public string? ResolveThumbnailFullPath(string? relativePath) => throw new NotSupportedException();
        public void CleanupOrphans(IReadOnlySet<Guid> knownClipIds, IReadOnlySet<string>? referencedThumbnails = null, Action<string>? onRemoved = null) => throw new NotSupportedException();
    }

    private static ClipEntry ImageEntry() => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Image,
        Formats = new[] { new ClipFormatRecord(0, "PNG", "p/image.png", 4, "sha") },
    };

    private static async Task Wait(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task Disabled_setting_skips_recognition()
    {
        var ocr = new FakeOcr();
        var repo = new FakeRepository { Entry = ImageEntry() };
        var worker = new ImageOcrWorker(ocr, repo, new FakePayloadStore(), () => new AppSettings { OcrSearchEnabled = false });

        worker.Enqueue(repo.Entry!.Id);
        await Wait(() => ocr.Calls > 0);

        Assert.Equal(0, ocr.Calls);
        Assert.Null(repo.StoredOcr);
    }

    [Fact]
    public async Task Enabled_worker_recognises_and_stores_text()
    {
        var ocr = new FakeOcr();
        var repo = new FakeRepository { Entry = ImageEntry() };
        var worker = new ImageOcrWorker(ocr, repo, new FakePayloadStore(), () => new AppSettings { OcrSearchEnabled = true });

        worker.Enqueue(repo.Entry!.Id);
        await Wait(() => repo.StoredOcr is not null);

        Assert.Equal(1, ocr.Calls);
        Assert.Equal("识别出的文字", repo.StoredOcr);
    }

    [Fact]
    public async Task Non_image_entries_are_ignored()
    {
        var ocr = new FakeOcr();
        var entry = new ClipEntry
        {
            Fingerprint = Guid.NewGuid().ToString("N"),
            Kind = ClipKind.Text,
            PreviewText = "text",
        };
        var repo = new FakeRepository { Entry = entry };
        var worker = new ImageOcrWorker(ocr, repo, new FakePayloadStore(), () => new AppSettings { OcrSearchEnabled = true });

        worker.Enqueue(entry.Id);
        await Wait(() => ocr.Calls > 0);

        Assert.Equal(0, ocr.Calls);
        Assert.Null(repo.StoredOcr);
    }

    [Fact]
    public async Task Entries_already_having_ocr_text_are_not_reprocessed()
    {
        var ocr = new FakeOcr();
        var entry = ImageEntry();
        entry.OcrText = "already done";
        var repo = new FakeRepository { Entry = entry };
        var worker = new ImageOcrWorker(ocr, repo, new FakePayloadStore(), () => new AppSettings { OcrSearchEnabled = true });

        worker.Enqueue(entry.Id);
        await Wait(() => ocr.Calls > 0);

        Assert.Equal(0, ocr.Calls);
    }

    [Fact]
    public async Task Missing_entry_is_skipped_quietly()
    {
        var ocr = new FakeOcr();
        var repo = new FakeRepository { Entry = null };
        var worker = new ImageOcrWorker(ocr, repo, new FakePayloadStore(), () => new AppSettings { OcrSearchEnabled = true });

        worker.Enqueue(Guid.NewGuid());
        await Task.Delay(200);

        Assert.Equal(0, ocr.Calls);
        Assert.Null(repo.StoredOcr);
    }

    [Fact]
    public async Task Backfill_queues_every_image_card_without_text()
    {
        var ocr = new FakeOcr();
        var repo = new FakeRepository
        {
            Entry = ImageEntry(), // GetAll returns the shared list below
        };
        var first = ImageEntry();
        var second = ImageEntry();
        second.OcrText = "already";
        var textEntry = new ClipEntry { Fingerprint = "t", Kind = ClipKind.Text, PreviewText = "x" };
        repo.All.AddRange(new[] { first, second, textEntry });

        var worker = new ImageOcrWorker(ocr, repo, new FakePayloadStore(), () => new AppSettings { OcrSearchEnabled = true });
        var queued = worker.Backfill();

        Assert.Equal(1, queued);
        await Wait(() => repo.StoredOcr is not null);
        Assert.Equal(1, ocr.Calls);
    }

    [Fact]
    public async Task Unavailable_engine_yields_no_text_and_no_crash()
    {
        var ocr = new FakeOcr { Result = null };
        var repo = new FakeRepository { Entry = ImageEntry() };
        var worker = new ImageOcrWorker(ocr, repo, new FakePayloadStore(), () => new AppSettings { OcrSearchEnabled = true });

        worker.Enqueue(repo.Entry!.Id);
        await Wait(() => ocr.Calls > 0);

        Assert.Equal(1, ocr.Calls);
        Assert.Null(repo.StoredOcr);
    }

    [Fact]
    public async Task Duplicate_enqueues_are_deduplicated()
    {
        var ocr = new FakeOcr();
        var repo = new FakeRepository { Entry = ImageEntry() };
        var worker = new ImageOcrWorker(ocr, repo, new FakePayloadStore(), () => new AppSettings { OcrSearchEnabled = true });

        worker.Enqueue(repo.Entry!.Id);
        worker.Enqueue(repo.Entry.Id);
        await Wait(() => repo.StoredOcr is not null);
        await Task.Delay(100);

        Assert.Equal(1, ocr.Calls);
    }
}
