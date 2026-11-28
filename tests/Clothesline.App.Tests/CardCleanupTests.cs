using Clothesline.App;
using Clothesline.Core;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>
/// Payload/thumbnail cleanup orchestration behind delete, undo and
/// clear-unpinned: which file goes, and which content-hash-shared thumbnail
/// must survive because another card still uses it.
/// </summary>
public class CardCleanupTests
{
    [Fact]
    public void DropCardFiles_removes_the_payload_directory_and_unreferenced_thumbnail()
    {
        var repo = new FakeRepository();
        var payloads = new RecordingPayloadStore();
        var clipId = Guid.NewGuid();

        CardCleanup.DropCardFiles(repo, payloads, clipId, @"thumbnails\hash.png");

        Assert.Equal(new[] { clipId }, payloads.DeletedPayloadDirs);
        Assert.Equal(new[] { @"thumbnails\hash.png" }, payloads.DeletedThumbnails);
    }

    [Fact]
    public void DropCardFiles_keeps_a_thumbnail_another_card_references()
    {
        var repo = new FakeRepository();
        repo.Referenced.Add(@"thumbnails\shared.png");
        var payloads = new RecordingPayloadStore();

        CardCleanup.DropCardFiles(repo, payloads, Guid.NewGuid(), @"thumbnails\shared.png");

        Assert.Single(payloads.DeletedPayloadDirs);
        Assert.Empty(payloads.DeletedThumbnails);
    }

    [Fact]
    public void DropOrphanedFiles_deletes_payload_files_through_the_validated_store_path()
    {
        var repo = new FakeRepository();
        var payloads = new RecordingPayloadStore();

        CardCleanup.DropOrphanedFiles(
            repo,
            payloads,
            new[] { @"payloads\a\0001.bin", @"payloads\b\0001.bin" },
            Array.Empty<string>());

        Assert.Equal(
            new[] { @"payloads\a\0001.bin", @"payloads\b\0001.bin" },
            payloads.DeletedFiles);
    }

    [Fact]
    public void DropOrphanedFiles_keeps_thumbnails_still_referenced_by_surviving_cards()
    {
        var repo = new FakeRepository();
        repo.Referenced.Add(@"thumbnails\pinned.png");
        var payloads = new RecordingPayloadStore();

        CardCleanup.DropOrphanedFiles(
            repo,
            payloads,
            Array.Empty<string>(),
            new[] { @"thumbnails\pinned.png", @"thumbnails\orphan.png" });

        Assert.Equal(new[] { @"thumbnails\orphan.png" }, payloads.DeletedThumbnails);
    }

    private sealed class FakeRepository : IClipRepository
    {
        public HashSet<string> Referenced { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool IsThumbnailReferenced(string? thumbnailRelativePath) =>
            thumbnailRelativePath is not null && Referenced.Contains(thumbnailRelativePath);

        public void InsertWithFormats(ClipEntry entry) => throw new NotSupportedException();

        public Guid UpsertByFingerprint(ClipEntry entry) => throw new NotSupportedException();

        public ClipEntry? FindByFingerprint(string fingerprint) => throw new NotSupportedException();

        public ClipEntry? GetById(Guid id) => throw new NotSupportedException();

        public IReadOnlyList<ClipEntry> GetRecent(int limit) => throw new NotSupportedException();

        public IReadOnlyList<ClipEntry> GetAll() => throw new NotSupportedException();

        public void SetPinned(Guid id, bool pinned) => throw new NotSupportedException();

        public (IReadOnlyList<string> Paths, string? ThumbnailPath) Delete(Guid id) =>
            throw new NotSupportedException();

        public (int PayloadCount, IReadOnlyList<string> PayloadPaths, IReadOnlyList<string> ThumbnailPaths) ClearUnpinned() =>
            throw new NotSupportedException();

        public IReadOnlyList<(Guid Id, IReadOnlyList<string> Paths, string? ThumbnailPath)> ApplyRetention(RetentionOptions options) =>
            throw new NotSupportedException();

        public IReadOnlySet<Guid> GetAllIds() => throw new NotSupportedException();

        public long GetTotalPayloadBytes() => throw new NotSupportedException();

        public void SetOcrText(Guid id, string? ocrText) => throw new NotSupportedException();
    }

    private sealed class RecordingPayloadStore : IPayloadStore
    {
        public List<Guid> DeletedPayloadDirs { get; } = new();

        public List<string> DeletedFiles { get; } = new();

        public List<string> DeletedThumbnails { get; } = new();

        public void DeletePayloads(Guid clipId) => DeletedPayloadDirs.Add(clipId);

        public void DeletePayloadFile(string relativePath) => DeletedFiles.Add(relativePath);

        public void DeleteThumbnail(string? relativePath)
        {
            if (relativePath is not null)
            {
                DeletedThumbnails.Add(relativePath);
            }
        }

        public IReadOnlyList<StagedFormat> StagePayloads(Guid clipId, IReadOnlyList<(int FormatId, string FormatName, byte[] Payload)> formats) =>
            throw new NotSupportedException();

        public void PromoteStaging(Guid clipId) => throw new NotSupportedException();

        public void AbortStaging(Guid clipId) => throw new NotSupportedException();

        public byte[] ReadPayload(string relativePath) => throw new NotSupportedException();

        public bool ValidatePayload(string relativePath, long expectedLength, string expectedSha256) =>
            throw new NotSupportedException();

        public bool PayloadFileExists(string relativePath, long expectedLength) =>
            throw new NotSupportedException();

        public string? ResolveThumbnailFullPath(string? relativePath) => throw new NotSupportedException();

        public void CleanupOrphans(
            IReadOnlySet<Guid> knownClipIds,
            IReadOnlySet<string>? referencedThumbnails = null,
            Action<string>? onRemoved = null) => throw new NotSupportedException();
    }
}
