using System.Text;
using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

/// <summary>
/// Capture pipeline tests over fake repository/store/thumbnail providers —
/// the real system clipboard is never touched.
/// </summary>
public class CapturePipelineTests
{
    private static byte[] Utf16(string text) => Encoding.Unicode.GetBytes(text + "\0");

    private static ClipboardPayload TextPayload(string text) =>
        new(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", Utf16(text));

    private static ClipboardPayload HDropPayload(params string[] paths) =>
        new(ClipboardFormats.CfHDrop, "CF_HDROP", FileDropParser.BuildHDrop(paths));

    private static CapturedGeneration Gen(params ClipboardPayload[] payloads) =>
        new(1, 1000, "source-app", "source.exe", payloads);

    private sealed class FakeRepository : IClipRepository
    {
        public List<ClipEntry> Entries { get; } = new();
        public int InsertCalls { get; private set; }
        public int UpsertCalls { get; private set; }
        public bool ThrowOnInsert { get; set; }

        public void InsertWithFormats(ClipEntry entry)
        {
            InsertCalls++;
            if (ThrowOnInsert)
            {
                throw new InvalidOperationException("simulated insert failure");
            }

            Entries.Add(entry);
        }

        public Guid UpsertByFingerprint(ClipEntry entry)
        {
            UpsertCalls++;
            var existing = Entries.First(e => e.Fingerprint == entry.Fingerprint);
            existing.LastCopiedAtUtcMs = entry.LastCopiedAtUtcMs;
            existing.SourceName = entry.SourceName;
            return existing.Id;
        }

        public ClipEntry? FindByFingerprint(string fingerprint) =>
            Entries.FirstOrDefault(e => e.Fingerprint == fingerprint);

        public ClipEntry? GetById(Guid id) => Entries.FirstOrDefault(e => e.Id == id);

        public IReadOnlyList<ClipEntry> GetRecent(int limit) => Entries.Take(limit).ToList();

        public IReadOnlyList<ClipEntry> GetAll() => Entries;

        public void SetPinned(Guid id, bool pinned) { }

        public (IReadOnlyList<string>, string?) Delete(Guid id) => (Array.Empty<string>(), null);

        public (int, IReadOnlyList<string>, IReadOnlyList<string>) ClearUnpinned() => (0, Array.Empty<string>(), Array.Empty<string>());

        public IReadOnlyList<(Guid, IReadOnlyList<string>, string?)> ApplyRetention(RetentionOptions options)
        {
            // Manual script wins (tests for thumbnail-reference handling feed
            // the pipeline an explicit eviction set).
            if (RetentionEvictions.Count > 0)
            {
                var manual = RetentionEvictions.ToList();
                RetentionEvictions.Clear();
                foreach (var (id, _, _) in manual)
                {
                    Entries.RemoveAll(e => e.Id == id);
                }

                return manual;
            }

            // Otherwise behave like the real repository: compute by policy,
            // delete the rows and report their payload paths.
            var evicted = new List<(Guid, IReadOnlyList<string>, string?)>();
            foreach (var id in RetentionPolicy.ComputeEvictions(Entries, options))
            {
                var entry = Entries.First(e => e.Id == id);
                Entries.Remove(entry);
                evicted.Add((id, entry.Formats.Select(f => f.RelativePath).ToList(), entry.ThumbnailRelativePath));
            }

            return evicted;
        }

        /// <summary>What the next ApplyRetention reports as evicted (and the
        /// pipeline must clean up).</summary>
        public List<(Guid, IReadOnlyList<string>, string?)> RetentionEvictions { get; } = new();

        /// <summary>Thumbnails still referenced by a surviving row.</summary>
        public HashSet<string> ReferencedThumbnails { get; } = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlySet<Guid> GetAllIds() => Entries.Select(e => e.Id).ToHashSet();

                public long GetTotalPayloadBytes() => Entries.Sum(e => e.PayloadBytes);

        public void SetOcrText(Guid id, string? ocrText)
        {
            var entry = Entries.FirstOrDefault(e => e.Id == id);
            if (entry is not null)
            {
                entry.OcrText = ocrText;
            }
        }

        public bool IsThumbnailReferenced(string? thumbnailRelativePath) =>
            thumbnailRelativePath is not null && ReferencedThumbnails.Contains(thumbnailRelativePath);
    }

    private sealed class FakePayloadStore : IPayloadStore
    {
        public List<Guid> Staged { get; } = new();
        public List<Guid> Promoted { get; } = new();
        public List<Guid> Aborted { get; } = new();
        public List<Guid> DeletedPayloads { get; } = new();
        public List<string> DeletedThumbnails { get; } = new();

        public IReadOnlyList<StagedFormat> StagePayloads(Guid clipId, IReadOnlyList<(int FormatId, string FormatName, byte[] Payload)> formats)
        {
            Staged.Add(clipId);
            return formats
                .Select((f, i) => new StagedFormat(f.FormatId, f.FormatName, $"payloads\\{clipId:N}\\{i + 1:D4}.bin", f.Payload.Length, "hash"))
                .ToList();
        }

        public Exception? PromoteFailure { get; set; }

        public Exception? AbortFailure { get; set; }

        public void PromoteStaging(Guid clipId)
        {
            if (PromoteFailure is not null)
            {
                throw PromoteFailure;
            }

            Promoted.Add(clipId);
        }

        public void AbortStaging(Guid clipId)
        {
            Aborted.Add(clipId);
            if (AbortFailure is not null)
            {
                throw AbortFailure;
            }
        }

        public void DeletePayloads(Guid clipId) => DeletedPayloads.Add(clipId);

        public void DeleteThumbnail(string? relativePath)
        {
            if (relativePath is not null)
            {
                DeletedThumbnails.Add(relativePath);
            }
        }

        public List<string> DeletedFiles { get; } = new();

        public void DeletePayloadFile(string relativePath)
        {
            DeletedFiles.Add(relativePath);
        }

        public byte[] ReadPayload(string relativePath) => Array.Empty<byte>();

        public bool ValidatePayload(string relativePath, long expectedLength, string expectedSha256) => true;

        public bool PayloadFileExists(string relativePath, long expectedLength) => true;

        public string? ResolveThumbnailFullPath(string? relativePath) => null;

        public void CleanupOrphans(IReadOnlySet<Guid> knownClipIds, IReadOnlySet<string>? referencedThumbnails = null, Action<string>? onRemoved = null) { }
    }

    private sealed class FakeThumbnails : IThumbnailProvider
    {
        public bool Enabled { get; set; } = true;

        public ThumbnailResult? TryCreate(ClipboardPayload payload, int width, int height, string contentHash) =>
            Enabled ? new ThumbnailResult($"thumbnails\\{contentHash.ToLowerInvariant()}.png", width, height) : null;
    }

    private static (CapturePipeline Pipeline, FakeRepository Repo, FakePayloadStore Store, FakeThumbnails Thumbs) Create(
        AppSettings? settings = null)
    {
        var repo = new FakeRepository();
        var store = new FakePayloadStore();
        var thumbs = new FakeThumbnails();
        var captured = settings ?? new AppSettings();
        var pipeline = new CapturePipeline(repo, store, thumbs, () => captured);
        return (pipeline, repo, store, thumbs);
    }

    [Fact]
    public async Task Text_capture_stages_promotes_and_inserts()
    {
        var (pipeline, repo, store, _) = Create();

        ClipEntry? stored = null;
        pipeline.ClipStored += (_, e) => stored = e;
        var entry = await pipeline.CaptureAsync(Gen(TextPayload("hello world")), CancellationToken.None);

        Assert.NotNull(entry);
        Assert.Equal(ClipKind.Text, entry!.Kind);
        Assert.Equal("hello world", entry.PreviewText);
        Assert.Single(repo.Entries);
        Assert.Single(store.Staged);
        Assert.Single(store.Promoted);
        Assert.Empty(store.Aborted);
        Assert.Same(entry, stored);
        Assert.Single(entry.Formats);
    }

    [Fact]
    public async Task Failed_capture_runs_both_cleanup_steps_and_keeps_the_root_cause()
    {
        // Compensation is best-effort: when the staged directory cannot be
        // removed (a locked file), the payload deletion must still run and
        // the caller must see the root cause, not the cleanup failure.
        var (pipeline, _, store, _) = Create();
        store.PromoteFailure = new IOException("root cause: promote failed");
        store.AbortFailure = new IOException("cleanup clash: staged file locked");

        var ex = await Assert.ThrowsAsync<IOException>(
            () => pipeline.CaptureAsync(Gen(TextPayload("hello world")), CancellationToken.None));

        Assert.Equal("root cause: promote failed", ex.Message);
        Assert.Single(store.Aborted);
        Assert.Single(store.DeletedPayloads);
    }

    [Fact]
    public async Task Retention_keeps_a_thumbnail_that_a_surviving_card_still_references()
    {
        // Thumbnails are content-hash named and shared: evicting one row must
        // not delete the file another (e.g. pinned) card still uses.
        var (pipeline, repo, store, _) = Create();
        var evictedId = Guid.NewGuid();
        const string shared = "thumbnails\\sharedhash.png";
        repo.RetentionEvictions.Add((evictedId, Array.Empty<string>(), shared));
        repo.ReferencedThumbnails.Add(shared);

        await pipeline.CaptureAsync(Gen(TextPayload("hello world")), CancellationToken.None);

        Assert.Empty(store.DeletedThumbnails);
    }

    [Fact]
    public async Task Retention_deletes_a_thumbnail_no_surviving_card_references()
    {
        var (pipeline, repo, store, _) = Create();
        var evictedId = Guid.NewGuid();
        const string orphaned = "thumbnails\\orphanhash.png";
        repo.RetentionEvictions.Add((evictedId, Array.Empty<string>(), orphaned));

        await pipeline.CaptureAsync(Gen(TextPayload("hello world")), CancellationToken.None);

        Assert.Contains(orphaned, store.DeletedThumbnails);
    }

    [Fact]
    public async Task Catchup_read_of_stored_content_keeps_the_original_timestamps()
    {
        // The startup catch-up must not pretend the user copied again: an
        // already-stored card keeps its timestamps and source untouched.
        var (pipeline, repo, _, _) = Create();
        var first = await pipeline.CaptureAsync(Gen(TextPayload("already stored")), CancellationToken.None);
        Assert.NotNull(first);
        var originalLastCopied = first!.LastCopiedAtUtcMs;

        var catchUp = Gen(TextPayload("already stored")) with { IsCatchUp = true, CopiedAtUtcMs = 999_999 };
        var second = await pipeline.CaptureAsync(catchUp, CancellationToken.None);

        Assert.NotNull(second);
        Assert.Equal(first.Id, second!.Id);
        Assert.Equal(originalLastCopied, second.LastCopiedAtUtcMs);
        Assert.Equal(0, repo.UpsertCalls); // no timestamp rewrite for catch-up reads
    }

    [Fact]
    public async Task Whitespace_only_text_is_not_captured()
    {
        var (pipeline, repo, _, _) = Create();

        var entry = await pipeline.CaptureAsync(Gen(TextPayload("   \r\n\t")), CancellationToken.None);

        Assert.Null(entry);
        Assert.Empty(repo.Entries);
    }

    [Fact]
    public async Task Standalone_url_classifies_as_link_with_host_title()
    {
        var (pipeline, _, _, _) = Create();

        var entry = await pipeline.CaptureAsync(Gen(TextPayload("https://Example.COM/page")), CancellationToken.None);

        Assert.NotNull(entry);
        Assert.Equal(ClipKind.Link, entry!.Kind);
        Assert.Equal("example.com", entry.DisplayTitle);
    }

    [Fact]
    public async Task Standalone_colour_token_captures_as_color_kind()
    {
        var (pipeline, repo, _, _) = Create();

        var entry = await pipeline.CaptureAsync(Gen(TextPayload("#2F6299")), CancellationToken.None);

        Assert.NotNull(entry);
        Assert.Equal(ClipKind.Color, entry!.Kind);
        Assert.Equal("#2F6299", entry.DisplayTitle);
        Assert.Equal("#2F6299", entry.PreviewText);
    }

    [Fact]
    public async Task Colour_and_text_payloads_are_separate_cards()
    {
        var (pipeline, repo, _, _) = Create();

        await pipeline.CaptureAsync(Gen(TextPayload("#2F6299")), CancellationToken.None);
        await pipeline.CaptureAsync(Gen(TextPayload("just a hex string #2F6299")), CancellationToken.None);

        Assert.Equal(2, repo.Entries.Count);
        Assert.Contains(repo.Entries, e => e.Kind == ClipKind.Color);
        Assert.Contains(repo.Entries, e => e.Kind == ClipKind.Text);
    }

    [Fact]
    public async Task File_list_captures_as_files_kind()
    {
        var (pipeline, _, _, _) = Create();

        var entry = await pipeline.CaptureAsync(Gen(HDropPayload(@"C:\a\report.docx", @"C:\b\img.png")), CancellationToken.None);

        Assert.NotNull(entry);
        Assert.Equal(ClipKind.Files, entry!.Kind);
        Assert.Equal("2 个文件", entry.DisplayTitle);
        Assert.Contains("report.docx", entry.FileListJson);
    }

    [Fact]
    public async Task Image_capture_uses_thumbnail_provider()
    {
        var (pipeline, _, _, thumbs) = Create();

        var png = new byte[]
        {
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
            0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0,
            0x1F, 0x15, 0xC4, 0x89,
            0, 0, 0, 0, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
        };
        var entry = await pipeline.CaptureAsync(
            Gen(new ClipboardPayload(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", new byte[] { 0 })), CancellationToken.None);

        // A bare NUL text payload is empty; send only a PNG payload instead.
        entry = await pipeline.CaptureAsync(
            Gen(new ClipboardPayload(0, ClipboardFormats.PngFormatName, png)), CancellationToken.None);

        Assert.NotNull(entry);
        Assert.Equal(ClipKind.Image, entry!.Kind);
        Assert.Equal("1×1", entry.DisplayTitle);
        Assert.NotNull(entry.ThumbnailRelativePath);
        Assert.True(thumbs.Enabled);
    }

    [Fact]
    public async Task Same_content_refreshes_existing_card_without_duplicate()
    {
        var (pipeline, repo, store, _) = Create();

        var first = await pipeline.CaptureAsync(Gen(TextPayload("same")), CancellationToken.None);
        var second = await pipeline.CaptureAsync(
            new CapturedGeneration(2, 5000, "other-app", null, new[] { TextPayload("same") }), CancellationToken.None);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(first!.Id, second!.Id);
        Assert.Equal(1, repo.InsertCalls);
        Assert.Equal(1, repo.UpsertCalls);
        Assert.Single(store.Staged); // no re-staging for dedup refresh
        Assert.Equal(5000, second.LastCopiedAtUtcMs);
    }

    [Fact]
    public async Task Excluded_process_is_not_captured()
    {
        var (pipeline, repo, _, _) = Create(new AppSettings { ExcludedProcesses = new[] { "source-app" } });

        var entry = await pipeline.CaptureAsync(Gen(TextPayload("secret")), CancellationToken.None);

        Assert.Null(entry);
        Assert.Empty(repo.Entries);
    }

    [Fact]
    public async Task Capture_type_switches_gate_by_kind()
    {
        var (pipelineTextOff, repo1, _, _) = Create(new AppSettings { CaptureText = false });
        var (pipelineImagesOff, repo2, _, thumbs) = Create(new AppSettings { CaptureImage = false });

        await pipelineTextOff.CaptureAsync(Gen(TextPayload("text")), CancellationToken.None);
        var png = BuildPng(2, 3);
        await pipelineImagesOff.CaptureAsync(
            Gen(new ClipboardPayload(0, ClipboardFormats.PngFormatName, png)), CancellationToken.None);

        Assert.Empty(repo1.Entries);
        Assert.Empty(repo2.Entries);
    }

    [Fact]
    public async Task Insert_failure_compensates_staging_and_payloads()
    {
        var (pipeline, repo, store, _) = Create();
        repo.ThrowOnInsert = true;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => pipeline.CaptureAsync(Gen(TextPayload("boom")), CancellationToken.None));

        Assert.Single(store.Staged);
        // Promotion happens before the insert; the compensation runs both
        // AbortStaging (no-op after promotion) and DeletePayloads.
        Assert.Single(store.Promoted);
        Assert.Single(store.Aborted);
        Assert.Single(store.DeletedPayloads);
        Assert.Empty(repo.Entries);
    }

    [Fact]
    public async Task Retention_evicts_the_captured_entry_once_the_entries_limit_is_exceeded()
    {
        // The fake now enforces the policy like the real repository, so this
        // exercises the pipeline's eviction cleanup instead of asserting a
        // no-op: a second capture evicts the first entry and its payload
        // files are deleted.
        var (pipeline, repo, store, _) = Create(new AppSettings { MaxEntries = 1 });

        var first = await pipeline.CaptureAsync(Gen(TextPayload("first")), CancellationToken.None);
        var second = await pipeline.CaptureAsync(Gen(TextPayload("second")), CancellationToken.None);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Single(repo.Entries);
        Assert.Equal(second!.Id, repo.Entries[0].Id);
        Assert.Contains(first!.Id, store.DeletedPayloads);
        Assert.DoesNotContain(second.Id, store.DeletedPayloads);
    }

    private static byte[] BuildPng(int width, int height)
    {
        var png = new byte[33];
        var signature = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        signature.CopyTo(png, 0);
        png[11] = 0x0D;
        png[16] = (byte)(width >> 24);
        png[17] = (byte)(width >> 16);
        png[18] = (byte)(width >> 8);
        png[19] = (byte)width;
        png[20] = (byte)(height >> 24);
        png[21] = (byte)(height >> 16);
        png[22] = (byte)(height >> 8);
        png[23] = (byte)height;
        return png;
    }
}
