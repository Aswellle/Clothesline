using Clothesline.Core;
using Clothesline.Storage;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Clothesline.Storage.Tests;

/// <summary>Schema v1 → v2 migration: OCR text column, data preserved.</summary>
public class SchemaMigrationTests
{
    private static void CreateLegacyV1Database(string file)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = file,
            Mode = SqliteOpenMode.ReadWriteCreate,
        }.ToString());
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE clips (
                id TEXT PRIMARY KEY,
                fingerprint TEXT NOT NULL,
                kind TEXT NOT NULL,
                preview_text TEXT,
                display_title TEXT,
                source_name TEXT NOT NULL,
                source_executable TEXT,
                copied_at_utc INTEGER NOT NULL,
                last_copied_at_utc INTEGER NOT NULL,
                pinned INTEGER NOT NULL DEFAULT 0,
                payload_bytes INTEGER NOT NULL DEFAULT 0,
                thumbnail_relative_path TEXT,
                file_list_json TEXT
            );
            CREATE UNIQUE INDEX idx_clips_fingerprint ON clips(fingerprint);
            CREATE TABLE clip_formats (
                clip_id TEXT NOT NULL REFERENCES clips(id) ON DELETE CASCADE,
                format_id INTEGER NOT NULL,
                format_name TEXT NOT NULL,
                relative_path TEXT NOT NULL,
                byte_length INTEGER NOT NULL,
                sha256 TEXT NOT NULL,
                PRIMARY KEY (clip_id, format_id, format_name)
            );
            CREATE TABLE settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            INSERT INTO clips (id, fingerprint, kind, preview_text, display_title, source_name,
                               source_executable, copied_at_utc, last_copied_at_utc, pinned,
                               payload_bytes, thumbnail_relative_path, file_list_json)
            VALUES ('6d1e6b9f-1111-4e11-9d9d-000000000001', 'fp-legacy', 'text', 'legacy body', NULL,
                    'legacy', NULL, 1000, 1000, 0, 10, NULL, NULL);
            PRAGMA user_version = 1;
            """;
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public void Legacy_v1_database_upgrades_to_v2_preserving_rows()
    {
        var storage = new TempStorage();
        using var _ = storage;
        var file = storage.Paths.DatabaseFile;
        CreateLegacyV1Database(file);

        var database = new SqliteDatabase(file);
        database.Initialize();

        using var connection = database.OpenConnection();
        var version = Convert.ToInt64(new SqliteCommand("PRAGMA user_version;", connection).ExecuteScalar());
        Assert.Equal(2, version);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT preview_text, ocr_text FROM clips WHERE fingerprint = 'fp-legacy';";
        using var reader = cmd.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal("legacy body", reader.GetString(0));
        Assert.True(reader.IsDBNull(1));
    }

    [Fact]
    public void SetOcrText_stores_updates_and_clears()
    {
        var storage = new TempStorage();
        using var _ = storage;
        var database = new SqliteDatabase(storage.Paths.DatabaseFile);
        database.Initialize();
        var repo = new ClipRepository(database);

        var payload = System.Text.Encoding.Unicode.GetBytes("x\0");
        var entry = new ClipEntry
        {
            Fingerprint = ClipboardPolicy.ComputeFingerprint(ClipKind.Image, new[] { ("PNG", payload) }),
            Kind = ClipKind.Image,
            SourceName = "test",
            CopiedAtUtcMs = 1,
            LastCopiedAtUtcMs = 1,
            Formats = new[] { new ClipFormatRecord(0, "PNG", "p/image.png", payload.Length, "sha") },
        };
        repo.InsertWithFormats(entry);

        repo.SetOcrText(entry.Id, "画面中的文字 123");
        Assert.Equal("画面中的文字 123", repo.GetById(entry.Id)!.OcrText);

        repo.SetOcrText(entry.Id, null);
        Assert.Null(repo.GetById(entry.Id)!.OcrText);
    }

    [Fact]
    public void Upsert_refresh_keeps_the_existing_ocr_text()
    {
        var storage = new TempStorage();
        using var _ = storage;
        var database = new SqliteDatabase(storage.Paths.DatabaseFile);
        database.Initialize();
        var repo = new ClipRepository(database);

        var payload = System.Text.Encoding.Unicode.GetBytes("#FF7F50\0");
        var entry = new ClipEntry
        {
            Fingerprint = ClipboardPolicy.ComputeFingerprint(ClipKind.Color, new[] { ("CF_UNICODETEXT", payload) }),
            Kind = ClipKind.Color,
            PreviewText = "#FF7F50",
            SourceName = "a",
            CopiedAtUtcMs = 1,
            LastCopiedAtUtcMs = 1,
        };
        repo.InsertWithFormats(entry);
        repo.SetOcrText(entry.Id, "keep me");

        repo.UpsertByFingerprint(new ClipEntry
        {
            Id = entry.Id,
            Fingerprint = entry.Fingerprint,
            LastCopiedAtUtcMs = 9999,
            SourceName = "b",
        });

        var loaded = repo.GetById(entry.Id)!;
        Assert.Equal(9999, loaded.LastCopiedAtUtcMs);
        Assert.Equal("keep me", loaded.OcrText);
    }
}
