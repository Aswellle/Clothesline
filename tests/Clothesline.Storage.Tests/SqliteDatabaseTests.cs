using Clothesline.Core;
using Clothesline.Storage;
using Xunit;

namespace Clothesline.Storage.Tests;

public sealed class TempStorage : IDisposable
{
    public string Root { get; }

    public TempStorage()
    {
        Root = Path.Combine(Path.GetTempPath(), "clothesline-tests", Guid.NewGuid().ToString("N"));
        Paths = StorageBootstrapper.EnsureDirectories(Root);
    }

    public StoragePaths Paths { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

public class SqliteDatabaseTests
{
    [Fact]
    public void Initialize_creates_the_current_schema()
    {
        using var storage = new TempStorage();
        var db = new SqliteDatabase(storage.Paths.DatabaseFile);

        db.Initialize();

        using var connection = db.OpenConnection();
        var version = Convert.ToInt64(new Microsoft.Data.Sqlite.SqliteCommand("PRAGMA user_version;", connection).ExecuteScalar());
        var tables = new List<string>();
        using (var cmd = new Microsoft.Data.Sqlite.SqliteCommand(
            "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name;", connection))
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
            {
                tables.Add(reader.GetString(0));
            }
        }

        Assert.Equal(SqliteDatabase.CurrentSchemaVersion, version);
        Assert.Contains("clips", tables);
        Assert.Contains("clip_formats", tables);
        Assert.Contains("settings", tables);
    }

    [Fact]
    public void Wal_mode_and_foreign_keys_are_enabled()
    {
        using var storage = new TempStorage();
        var db = new SqliteDatabase(storage.Paths.DatabaseFile);
        db.Initialize();

        using var connection = db.OpenConnection();
        var mode = new Microsoft.Data.Sqlite.SqliteCommand("PRAGMA journal_mode;", connection).ExecuteScalar();
        var fk = new Microsoft.Data.Sqlite.SqliteCommand("PRAGMA foreign_keys;", connection).ExecuteScalar();

        Assert.Equal("wal", Convert.ToString(mode));
        Assert.Equal(1L, Convert.ToInt64(fk));
    }

    [Fact]
    public void Newer_schema_version_is_rejected()
    {
        using var storage = new TempStorage();
        var db = new SqliteDatabase(storage.Paths.DatabaseFile);
        db.Initialize();

        using (var connection = db.OpenConnection())
        {
            new Microsoft.Data.Sqlite.SqliteCommand("PRAGMA user_version = 99;", connection).ExecuteNonQuery();
        }

        var newer = new SqliteDatabase(storage.Paths.DatabaseFile);
        Assert.Throws<InvalidOperationException>(() => newer.Initialize());
    }

    [Fact]
    public void Reinitialize_on_existing_v1_is_idempotent()
    {
        using var storage = new TempStorage();
        var db = new SqliteDatabase(storage.Paths.DatabaseFile);
        db.Initialize();
        db.Initialize();

        Assert.True(File.Exists(storage.Paths.DatabaseFile));
    }
}

public class ClipRepositoryTests
{
    private static (TempStorage Storage, ClipRepository Repo) Create()
    {
        var storage = new TempStorage();
        var db = new SqliteDatabase(storage.Paths.DatabaseFile);
        db.Initialize();
        return (storage, new ClipRepository(db));
    }

    private static ClipEntry TextEntry(string text, long lastCopied = 1000, string? source = null)
    {
        var payload = System.Text.Encoding.Unicode.GetBytes(text + "\0");
        return new ClipEntry
        {
            Fingerprint = ClipboardPolicy.ComputeFingerprint(ClipKind.Text, new[] { ("CF_UNICODETEXT", payload) }),
            Kind = ClipKind.Text,
            PreviewText = text,
            SourceName = source ?? "test",
            CopiedAtUtcMs = lastCopied,
            LastCopiedAtUtcMs = lastCopied,
            PayloadBytes = payload.Length,
            Formats = new[]
            {
                new ClipFormatRecord(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT",
                    $"payloads\\x\\0001-CF_UNICODETEXT.bin", payload.Length, "aa"),
            },
        };
    }

    [Fact]
    public void Insert_and_read_back_round_trip()
    {
        var (storage, repo) = Create();
        using var _ = storage;

        var entry = TextEntry("hello");
        repo.InsertWithFormats(entry);

        var recent = repo.GetRecent(10);

        Assert.Single(recent);
        Assert.Equal(entry.Id, recent[0].Id);
        Assert.Equal("hello", recent[0].PreviewText);
        Assert.Equal(ClipKind.Text, recent[0].Kind);
        Assert.Single(recent[0].Formats);
    }

    [Fact]
    public void Upsert_by_fingerprint_refreshes_without_duplicate()
    {
        var (storage, repo) = Create();
        using var _ = storage;

        var entry = TextEntry("same content", lastCopied: 1000);
        repo.InsertWithFormats(entry);

        var again = TextEntry("same content", lastCopied: 5000, source: "other-app");
        again.Formats = Array.Empty<ClipFormatRecord>();
        var id = repo.UpsertByFingerprint(again);

        Assert.Equal(entry.Id, id);
        Assert.Single(repo.GetRecent(10));

        var updated = repo.GetById(entry.Id)!;
        Assert.Equal(5000, updated.LastCopiedAtUtcMs);
        Assert.Equal("other-app", updated.SourceName);
    }

    [Fact]
    public void Color_kind_round_trips_through_storage()
    {
        var (storage, repo) = Create();
        using var _ = storage;

        var entry = TextEntry("#2F6299");
        entry.Kind = ClipKind.Color;
        repo.InsertWithFormats(entry);

        var loaded = repo.GetById(entry.Id)!;

        Assert.Equal(ClipKind.Color, loaded.Kind);
    }

    [Fact]
    public void Pin_toggle_persists()
    {
        var (storage, repo) = Create();
        using var _ = storage;

        var entry = TextEntry("pin me");
        repo.InsertWithFormats(entry);

        repo.SetPinned(entry.Id, true);
        Assert.True(repo.GetById(entry.Id)!.Pinned);

        repo.SetPinned(entry.Id, false);
        Assert.False(repo.GetById(entry.Id)!.Pinned);
    }

    [Fact]
    public void Delete_removes_clip_and_formats()
    {
        var (storage, repo) = Create();
        using var _ = storage;

        var entry = TextEntry("delete me");
        repo.InsertWithFormats(entry);

        var (paths, _) = repo.Delete(entry.Id);

        Assert.Null(repo.GetById(entry.Id));
        Assert.Single(paths);
        Assert.Empty(repo.GetAllIds());
    }

    [Fact]
    public void Clear_unpinned_keeps_pinned()
    {
        var (storage, repo) = Create();
        using var _ = storage;

        var pinned = TextEntry("pinned", lastCopied: 1);
        repo.InsertWithFormats(pinned);
        repo.SetPinned(pinned.Id, true);

        var a = TextEntry("a", lastCopied: 2);
        var b = TextEntry("b", lastCopied: 3);
        repo.InsertWithFormats(a);
        repo.InsertWithFormats(b);

        var (count, _, _) = repo.ClearUnpinned();

        Assert.Equal(2, count);
        Assert.Single(repo.GetRecent(10));
        Assert.Equal(pinned.Id, repo.GetRecent(10)[0].Id);
    }

    [Fact]
    public void Clear_unpinned_reports_thumbnail_paths_for_the_caller_to_delete()
    {
        var (storage, repo) = Create();
        using var _ = storage;

        var image = TextEntry("image-card", lastCopied: 2);
        image.Kind = ClipKind.Image;
        image.ThumbnailRelativePath = @"thumbnails\abc123.png";
        repo.InsertWithFormats(image);

        var (_, _, thumbnails) = repo.ClearUnpinned();

        Assert.Equal(new[] { @"thumbnails\abc123.png" }, thumbnails);
    }

    [Fact]
    public void Retention_evicts_oldest_unpinned()
    {
        var (storage, repo) = Create();
        using var _ = storage;

        var keep1 = TextEntry("keep-newest", lastCopied: 300);
        var keep2 = TextEntry("keep-mid", lastCopied: 200);
        var evict = TextEntry("evict-oldest", lastCopied: 100);
        repo.InsertWithFormats(evict);
        repo.InsertWithFormats(keep2);
        repo.InsertWithFormats(keep1);

        var evicted = repo.ApplyRetention(new RetentionOptions { MaxEntries = 2 });

        Assert.Single(evicted);
        Assert.Equal(evict.Id, evicted[0].Id);
        Assert.Equal(2, repo.GetRecent(10).Count);
    }

    [Fact]
    public void Total_payload_bytes_sum()
    {
        var (storage, repo) = Create();
        using var _ = storage;

        var e1 = TextEntry("one", lastCopied: 1);
        var e2 = TextEntry("two", lastCopied: 2);
        repo.InsertWithFormats(e1);
        repo.InsertWithFormats(e2);

        Assert.Equal(e1.PayloadBytes + e2.PayloadBytes, repo.GetTotalPayloadBytes());
    }
}
