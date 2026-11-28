using System.Security.Cryptography;
using Clothesline.Core;
using Clothesline.Storage;
using Xunit;

namespace Clothesline.Storage.Tests;

public class PayloadStoreTests
{
    private static (TempStorage Storage, PayloadStore Store) Create()
    {
        var storage = new TempStorage();
        return (storage, new PayloadStore(storage.Paths));
    }

    [Fact]
    public void Stage_and_promote_creates_payload_files()
    {
        var (storage, store) = Create();
        using var _ = storage;

        var clipId = Guid.NewGuid();
        var payload = new byte[] { 1, 2, 3, 4 };
        var staged = store.StagePayloads(clipId, new[] { (ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", payload) });

        Assert.Single(staged);
        Assert.Equal(payload.Length, staged[0].ByteLength);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(payload)), staged[0].Sha256, ignoreCase: true);

        store.PromoteStaging(clipId);

        var readBack = store.ReadPayload(staged[0].RelativePath);
        Assert.Equal(payload, readBack);
        Assert.True(store.ValidatePayload(staged[0].RelativePath, payload.Length, staged[0].Sha256));
        Assert.False(Directory.Exists(Path.Combine(store.StagingDirectory, clipId.ToString("N"))));
    }

    [Fact]
    public void Corrupt_payload_fails_validation()
    {
        var (storage, store) = Create();
        using var _ = storage;

        var clipId = Guid.NewGuid();
        var staged = store.StagePayloads(clipId, new[] { (13, "CF_UNICODETEXT", new byte[] { 9, 9 }) });
        store.PromoteStaging(clipId);

        var fullPath = Path.Combine(storage.Root, staged[0].RelativePath);
        File.WriteAllBytes(fullPath, new byte[] { 8, 8 });

        Assert.False(store.ValidatePayload(staged[0].RelativePath, 2, staged[0].Sha256));
        Assert.False(store.ValidatePayload(staged[0].RelativePath, 999, staged[0].Sha256)); // wrong length
    }

    [Fact]
    public void Path_traversal_is_rejected()
    {
        var (storage, store) = Create();
        using var _ = storage;

        Assert.Throws<ArgumentException>(() => store.ReadPayload("..\\outside.txt"));
        Assert.Throws<ArgumentException>(() => store.ReadPayload("payloads\\..\\..\\other\\secret"));
        Assert.Throws<ArgumentException>(() => store.ReadPayload(@"C:\Windows\system.ini"));
        Assert.Throws<DirectoryNotFoundException>(() => store.ReadPayload("payloads\\missing\\file.bin"));
    }

    [Fact]
    public void Delete_payloads_removes_directory()
    {
        var (storage, store) = Create();
        using var _ = storage;

        var clipId = Guid.NewGuid();
        store.StagePayloads(clipId, new[] { (13, "CF_UNICODETEXT", new byte[] { 7 }) });
        store.PromoteStaging(clipId);

        store.DeletePayloads(clipId);

        Assert.False(Directory.Exists(Path.Combine(store.PayloadsDirectory, clipId.ToString("N"))));
    }

    [Fact]
    public void Failed_insert_leaves_no_valid_metadata_pattern_abort_cleanup()
    {
        // Simulates the compensation flow used by the capture pipeline.
        var (storage, store) = Create();
        using var _ = storage;

        var clipId = Guid.NewGuid();
        store.StagePayloads(clipId, new[] { (13, "CF_UNICODETEXT", new byte[] { 7 }) });
        store.AbortStaging(clipId);

        Assert.False(Directory.Exists(Path.Combine(store.StagingDirectory, clipId.ToString("N"))));
        Assert.False(Directory.Exists(Path.Combine(store.PayloadsDirectory, clipId.ToString("N"))));
    }

    [Fact]
    public void Orphan_cleanup_removes_unknown_payload_directories_only()
    {
        var (storage, store) = Create();
        using var _ = storage;

        var knownId = Guid.NewGuid();
        var orphanId = Guid.NewGuid();
        foreach (var id in new[] { knownId, orphanId })
        {
            store.StagePayloads(id, new[] { (13, "CF_UNICODETEXT", new byte[] { 1 }) });
            store.PromoteStaging(id);
        }

        store.CleanupOrphans(new HashSet<Guid> { knownId });

        Assert.True(Directory.Exists(Path.Combine(store.PayloadsDirectory, knownId.ToString("N"))));
        Assert.False(Directory.Exists(Path.Combine(store.PayloadsDirectory, orphanId.ToString("N"))));
    }

    [Fact]
    public void Orphan_cleanup_never_touches_paths_outside_app_directories()
    {
        var (storage, store) = Create();
        using var _ = storage;

        // A decoy directory next to (not inside) the payloads directory.
        var decoy = Path.Combine(storage.Root, "important-user-files");
        Directory.CreateDirectory(decoy);
        File.WriteAllText(Path.Combine(decoy, "keep.txt"), "user data");

        store.CleanupOrphans(new HashSet<Guid>());

        Assert.True(Directory.Exists(decoy));
        Assert.True(File.Exists(Path.Combine(decoy, "keep.txt")));
    }

    [Fact]
    public void Thumbnails_resolve_from_the_stored_relative_form_and_the_bare_name()
    {
        var (storage, store) = Create();
        using var _ = storage;

        var dir = Path.Combine(storage.Root, "thumbnails");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "abc123.png"), new byte[] { 0x89, 0x50 });

        var stored = store.ResolveThumbnailFullPath(@"thumbnails\abc123.png");
        var bare = store.ResolveThumbnailFullPath("abc123.png");

        Assert.NotNull(stored);
        Assert.Equal(stored, bare);
        Assert.True(File.Exists(stored));
    }

    [Fact]
    public void Thumbnail_paths_outside_the_thumbnails_directory_are_rejected()
    {
        var (storage, store) = Create();
        using var _ = storage;

        Assert.Null(store.ResolveThumbnailFullPath(null));
        Assert.Null(store.ResolveThumbnailFullPath(@"C:\Windows\x.png"));
        Assert.Null(store.ResolveThumbnailFullPath(@"thumbnails\..\secret.png"));
        Assert.Null(store.ResolveThumbnailFullPath(@"thumbnails\sub\x.png"));
        Assert.Null(store.ResolveThumbnailFullPath("missing.png"));
    }

    [Fact]
    public void DeleteThumbnail_removes_the_stored_relative_file()
    {
        var (storage, store) = Create();
        using var _ = storage;

        var dir = Path.Combine(storage.Root, "thumbnails");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "deadbeef.png");
        File.WriteAllBytes(file, new byte[] { 1 });

        store.DeleteThumbnail(@"thumbnails\deadbeef.png");

        Assert.False(File.Exists(file));
    }

    [Fact]
    public void DeletePayloadFile_deletes_a_valid_stored_path()
    {
        var (storage, store) = Create();
        using var _ = storage;

        var dir = Path.Combine(storage.Paths.Payloads, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "0001-CF_TEXT.bin");
        File.WriteAllBytes(file, new byte[] { 1 });

        store.DeletePayloadFile($@"payloads\{Path.GetFileName(dir)}\0001-CF_TEXT.bin");

        Assert.False(File.Exists(file));
    }

    [Theory]
    [InlineData("..\\outside.txt")]
    [InlineData(@"C:\Windows\System32\drivers\etc\hosts")]
    [InlineData("payloads\\..\\..\\history.sqlite")]
    public void DeletePayloadFile_refuses_paths_that_escape_the_data_root(string relativePath)
    {
        // Database rows are untrusted for cleanup: the delete path applies the
        // same traversal validation as the read path, so a corrupted row can
        // never become an arbitrary-file-delete primitive.
        var (storage, store) = Create();
        using var _ = storage;

        var sentinel = Path.Combine(storage.Root, "history.sqlite");
        File.WriteAllBytes(sentinel, new byte[] { 7 });

        store.DeletePayloadFile(relativePath);

        Assert.True(File.Exists(sentinel));
    }

    [Theory]
    [InlineData("history.sqlite")]
    [InlineData("logs\\clothesline.log")]
    public void Read_and_validate_refuse_files_outside_the_payloads_directory(string relativePath)
    {
        // Anchoring only to the data root let a corrupted row name any file
        // under it (the database, the logs) and have its bytes read out as a
        // card payload. Stored payload paths always carry the payloads prefix.
        var (storage, store) = Create();
        using var _ = storage;

        File.WriteAllBytes(Path.Combine(storage.Root, "history.sqlite"), new byte[] { 7 });

        Assert.Throws<ArgumentException>(() => store.ReadPayload(relativePath));
        Assert.False(store.PayloadFileExists(relativePath, 1));
        Assert.False(store.ValidatePayload(relativePath, 1, "00"));
    }

    [Fact]
    public void Bootstrapper_creates_full_layout()
    {
        var root = Path.Combine(Path.GetTempPath(), "clothesline-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var paths = StorageBootstrapper.EnsureDirectories(root);

            Assert.True(Directory.Exists(paths.Payloads));
            Assert.True(Directory.Exists(paths.Staging));
            Assert.True(Directory.Exists(paths.Thumbnails));
            Assert.True(Directory.Exists(paths.Logs));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
