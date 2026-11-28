using Clothesline.Core;
using Microsoft.Data.Sqlite;

namespace Clothesline.Storage;

/// <summary>
/// SQLite-backed clip metadata repository. All writes are transactional;
/// format rows cascade with their clip. Connections are opened per operation
/// (pooled) — a single connection is never shared across threads.
/// </summary>
public sealed class ClipRepository : IClipRepository
{
    private readonly SqliteDatabase _database;

    public ClipRepository(SqliteDatabase database)
    {
        _database = database;
    }

    /// <summary>Inserts a new clip with its formats inside one transaction.</summary>
    public void InsertWithFormats(ClipEntry entry)
    {
        using var connection = _database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        try
        {
            InsertClipCore(connection, transaction, entry);
            InsertFormatsCore(connection, transaction, entry.Id, entry.Formats);
            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    /// <summary>
    /// Content dedup: when the fingerprint already exists, refreshes last_copied_at
    /// and source metadata, keeps pin state and original payload, and returns the
    /// existing id. Otherwise inserts and returns the new id.
    /// </summary>
    public Guid UpsertByFingerprint(ClipEntry entry)
    {
        using var connection = _database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        try
        {
            var existingId = QueryOptionalGuid(connection, transaction,
                "SELECT id FROM clips WHERE fingerprint = $fp;",
                ("$fp", entry.Fingerprint));

            if (existingId is { } id)
            {
                Execute(connection, transaction, """
                    UPDATE clips
                    SET last_copied_at_utc = $last,
                        source_name = $src,
                        source_executable = $srcexe
                    WHERE id = $id;
                    """,
                    ("$last", entry.LastCopiedAtUtcMs),
                    ("$src", entry.SourceName),
                    ("$srcexe", entry.SourceExecutable),
                    ("$id", id.ToString()));
                transaction.Commit();
                return id;
            }

            InsertClipCore(connection, transaction, entry);
            InsertFormatsCore(connection, transaction, entry.Id, entry.Formats);
            transaction.Commit();
            return entry.Id;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    public IReadOnlyList<ClipEntry> GetRecent(int limit)
    {
        using var connection = _database.OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, fingerprint, kind, preview_text, display_title, source_name,
                   source_executable, copied_at_utc, last_copied_at_utc, pinned,
                   payload_bytes, thumbnail_relative_path, file_list_json, ocr_text
            FROM clips
            ORDER BY pinned DESC, last_copied_at_utc DESC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", limit);
        return ReadEntries(cmd);
    }

    public IReadOnlyList<ClipEntry> GetAll()
    {
        using var connection = _database.OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, fingerprint, kind, preview_text, display_title, source_name,
                   source_executable, copied_at_utc, last_copied_at_utc, pinned,
                   payload_bytes, thumbnail_relative_path, file_list_json, ocr_text
            FROM clips
            ORDER BY pinned DESC, last_copied_at_utc DESC;
            """;
        return ReadEntries(cmd);
    }

    public ClipEntry? GetById(Guid id)
    {
        using var connection = _database.OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, fingerprint, kind, preview_text, display_title, source_name,
                   source_executable, copied_at_utc, last_copied_at_utc, pinned,
                   payload_bytes, thumbnail_relative_path, file_list_json, ocr_text
            FROM clips WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());
        var entries = ReadEntries(cmd);
        return entries.Count > 0 ? entries[0] : null;
    }

    public ClipEntry? FindByFingerprint(string fingerprint)
    {
        using var connection = _database.OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, fingerprint, kind, preview_text, display_title, source_name,
                   source_executable, copied_at_utc, last_copied_at_utc, pinned,
                   payload_bytes, thumbnail_relative_path, file_list_json, ocr_text
            FROM clips WHERE fingerprint = $fp;
            """;
        cmd.Parameters.AddWithValue("$fp", fingerprint);
        var entries = ReadEntries(cmd);
        return entries.Count > 0 ? entries[0] : null;
    }

    public void SetPinned(Guid id, bool pinned)
    {
        using var connection = _database.OpenConnection();
        Execute(connection, null, "UPDATE clips SET pinned = $pinned WHERE id = $id;",
            ("$pinned", pinned ? 1L : 0L),
            ("$id", id.ToString()));
    }

    /// <summary>
    /// Stores locally recognised OCR text for an image card (docs/00 §5.2 P2).
    /// Runs after capture on a background worker; never touches other columns.
    /// </summary>
    public void SetOcrText(Guid id, string? ocrText)
    {
        using var connection = _database.OpenConnection();
        Execute(connection, null, "UPDATE clips SET ocr_text = $ocr WHERE id = $id;",
            ("$ocr", ocrText),
            ("$id", id.ToString()));
    }

    /// <summary>Deletes one clip and returns its format paths and thumbnail for cleanup.</summary>
    public (IReadOnlyList<string> Paths, string? ThumbnailPath) Delete(Guid id)
    {
        using var connection = _database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        var paths = QueryFormatPaths(connection, transaction, id);
        var thumbnail = QueryThumbnailPath(connection, transaction, id);
        Execute(connection, transaction, "DELETE FROM clips WHERE id = $id;", ("$id", id.ToString()));
        transaction.Commit();
        return (paths, thumbnail);
    }

    /// <summary>
    /// Deletes every unpinned entry. Returns the payload files and thumbnails
    /// that are now orphaned so the caller can remove them from disk; the
    /// first element is the number of <em>payload files</em>, not cards (a
    /// card with several formats yields several paths).
    /// </summary>
    public (int PayloadCount, IReadOnlyList<string> PayloadPaths, IReadOnlyList<string> ThumbnailPaths) ClearUnpinned()
    {
        using var connection = _database.OpenConnection();
        using var transaction = connection.BeginTransaction();

        var paths = new List<string>();
        var thumbnails = new List<string>();
        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = """
                SELECT f.relative_path FROM clip_formats f
                JOIN clips c ON c.id = f.clip_id
                WHERE c.pinned = 0;
                """;
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                paths.Add(reader.GetString(0));
            }
        }

        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = "SELECT DISTINCT thumbnail_relative_path FROM clips WHERE pinned = 0 AND thumbnail_relative_path IS NOT NULL;";
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                thumbnails.Add(reader.GetString(0));
            }
        }

        Execute(connection, transaction, "DELETE FROM clips WHERE pinned = 0;");
        transaction.Commit();
        return (paths.Count, paths, thumbnails);
    }

    /// <summary>True when any stored clip still references the thumbnail file.
    /// Thumbnails are content-hash named and may be shared, so cleanup must
    /// consult this before deleting the file for one row.</summary>
    public bool IsThumbnailReferenced(string? thumbnailRelativePath)
    {
        if (string.IsNullOrWhiteSpace(thumbnailRelativePath))
        {
            return false;
        }

        using var connection = _database.OpenConnection();
        return QueryOptionalGuid(
            connection, null,
            "SELECT id FROM clips WHERE thumbnail_relative_path = $thumb LIMIT 1;",
            ("$thumb", thumbnailRelativePath)) is not null;
    }

    private static string? QueryThumbnailPath(SqliteConnection connection, SqliteTransaction? transaction, Guid clipId)
    {
        using var cmd = connection.CreateCommand();
        if (transaction is not null)
        {
            cmd.Transaction = transaction;
        }

        cmd.CommandText = "SELECT thumbnail_relative_path FROM clips WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", clipId.ToString());
        var result = cmd.ExecuteScalar();
        return result is string path ? path : null;
    }

    /// <summary>
    /// Applies retention; evictions are computed and deleted inside one write
    /// transaction so a concurrent pin commit between snapshot and delete is
    /// still honored (the delete re-checks pinned). Returns evicted entries
    /// with payload paths and thumbnails for cleanup.
    /// </summary>
    public IReadOnlyList<(Guid Id, IReadOnlyList<string> Paths, string? ThumbnailPath)> ApplyRetention(RetentionOptions options)
    {
        var evicted = new List<(Guid, IReadOnlyList<string>, string?)>();

        using var connection = _database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        var all = ReadAllWithinTransaction(connection, transaction);
        var evictIds = RetentionPolicy.ComputeEvictions(all, options);

        foreach (var id in evictIds)
        {
            var paths = QueryFormatPaths(connection, transaction, id);
            var thumbnail = QueryThumbnailPath(connection, transaction, id);
            Execute(connection, transaction, "DELETE FROM clips WHERE id = $id AND pinned = 0;", ("$id", id.ToString()));
            evicted.Add((id, paths, thumbnail));
        }

        transaction.Commit();
        return evicted;
    }

    private static IReadOnlyList<ClipEntry> ReadAllWithinTransaction(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            SELECT id, fingerprint, kind, preview_text, display_title, source_name,
                   source_executable, copied_at_utc, last_copied_at_utc, pinned,
                   payload_bytes, thumbnail_relative_path, file_list_json, ocr_text
            FROM clips
            ORDER BY pinned DESC, last_copied_at_utc DESC;
            """;
        return ReadEntries(cmd);
    }

    public IReadOnlySet<Guid> GetAllIds()
    {
        using var connection = _database.OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT id FROM clips;";
        var set = new HashSet<Guid>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            set.Add(reader.GetGuid(0));
        }

        return set;
    }

    public long GetTotalPayloadBytes()
    {
        using var connection = _database.OpenConnection();
        return QueryLong(connection, null, "SELECT COALESCE(SUM(payload_bytes), 0) FROM clips;");
    }

    private static void InsertClipCore(SqliteConnection connection, SqliteTransaction transaction, ClipEntry entry)
    {
        Execute(connection, transaction, """
            INSERT INTO clips (id, fingerprint, kind, preview_text, display_title, source_name,
                               source_executable, copied_at_utc, last_copied_at_utc, pinned,
                               payload_bytes, thumbnail_relative_path, file_list_json, ocr_text)
            VALUES ($id, $fp, $kind, $preview, $title, $src, $srcexe, $copied, $last, $pinned,
                    $bytes, $thumb, $files, $ocr);
            """,
            ("$id", entry.Id.ToString()),
            ("$fp", entry.Fingerprint),
            ("$kind", entry.Kind.ToString().ToLowerInvariant()),
            ("$preview", entry.PreviewText),
            ("$title", entry.DisplayTitle),
            ("$src", entry.SourceName),
            ("$srcexe", entry.SourceExecutable),
            ("$copied", entry.CopiedAtUtcMs),
            ("$last", entry.LastCopiedAtUtcMs),
            ("$pinned", entry.Pinned ? 1L : 0L),
            ("$bytes", entry.PayloadBytes),
            ("$thumb", entry.ThumbnailRelativePath),
            ("$files", entry.FileListJson),
            ("$ocr", entry.OcrText));
    }

    private static void InsertFormatsCore(SqliteConnection connection, SqliteTransaction transaction, Guid clipId, IReadOnlyList<ClipFormatRecord> formats)
    {
        foreach (var format in formats)
        {
            Execute(connection, transaction, """
                INSERT INTO clip_formats (clip_id, format_id, format_name, relative_path, byte_length, sha256)
                VALUES ($clip, $fid, $fname, $rpath, $len, $sha);
                """,
                ("$clip", clipId.ToString()),
                ("$fid", format.FormatId),
                ("$fname", format.FormatName),
                ("$rpath", format.RelativePath),
                ("$len", format.ByteLength),
                ("$sha", format.Sha256));
        }
    }

    private static IReadOnlyList<string> QueryFormatPaths(SqliteConnection connection, SqliteTransaction? transaction, Guid clipId)
    {
        var paths = new List<string>();
        using var cmd = connection.CreateCommand();
        if (transaction is not null)
        {
            cmd.Transaction = transaction;
        }

        cmd.CommandText = "SELECT relative_path FROM clip_formats WHERE clip_id = $id;";
        cmd.Parameters.AddWithValue("$id", clipId.ToString());
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            paths.Add(reader.GetString(0));
        }

        return paths;
    }

    private static IReadOnlyList<ClipEntry> ReadEntries(SqliteCommand cmd)
    {
        var entries = new List<ClipEntry>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var kind = ParseKind(reader.GetString(2));
            if (kind is null)
            {
                // Unknown kind: a corrupted or foreign row must not render as
                // an invented Text card — skip the row instead (fail closed).
                continue;
            }

            entries.Add(new ClipEntry
            {
                Id = reader.GetGuid(0),
                Fingerprint = reader.GetString(1),
                Kind = kind.Value,
                PreviewText = reader.IsDBNull(3) ? null : reader.GetString(3),
                DisplayTitle = reader.IsDBNull(4) ? null : reader.GetString(4),
                SourceName = reader.GetString(5),
                SourceExecutable = reader.IsDBNull(6) ? null : reader.GetString(6),
                CopiedAtUtcMs = reader.GetInt64(7),
                LastCopiedAtUtcMs = reader.GetInt64(8),
                Pinned = reader.GetInt64(9) != 0,
                PayloadBytes = reader.GetInt64(10),
                ThumbnailRelativePath = reader.IsDBNull(11) ? null : reader.GetString(11),
                FileListJson = reader.IsDBNull(12) ? null : reader.GetString(12),
                OcrText = reader.IsDBNull(13) ? null : reader.GetString(13),
            });
        }

        if (entries.Count > 0)
        {
            LoadFormats(cmd.Connection!, entries);
        }

        return entries;
    }

    /// <summary>Hydrates the format list for the given entries only.</summary>
    private static void LoadFormats(SqliteConnection connection, IReadOnlyList<ClipEntry> entries)
    {
        var byId = entries.ToDictionary(e => e.Id, e => new List<ClipFormatRecord>());

        using var cmd = connection.CreateCommand();
        var clauses = new List<string>(byId.Count);
        for (var i = 0; i < byId.Count; i++)
        {
            var name = $"$id{i}";
            clauses.Add(name);
            cmd.Parameters.AddWithValue(name, byId.Keys.ElementAt(i).ToString());
        }

        cmd.CommandText = $"""
            SELECT clip_id, format_id, format_name, relative_path, byte_length, sha256
            FROM clip_formats
            WHERE clip_id IN ({string.Join(", ", clauses)});
            """;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            if (byId.TryGetValue(reader.GetGuid(0), out var list))
            {
                list.Add(new ClipFormatRecord(
                    reader.GetInt32(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetInt64(4),
                    reader.GetString(5)));
            }
        }

        foreach (var entry in entries)
        {
            entry.Formats = byId[entry.Id];
        }
    }

    private static ClipKind? ParseKind(string value) => value switch
    {
        "text" => ClipKind.Text,
        "link" => ClipKind.Link,
        "image" => ClipKind.Image,
        "files" => ClipKind.Files,
        "color" => ClipKind.Color,
        _ => null,
    };

    private static void Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var cmd = connection.CreateCommand();
        if (transaction is not null)
        {
            cmd.Transaction = transaction;
        }

        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value ?? System.DBNull.Value);
        }

        cmd.ExecuteNonQuery();
    }

    private static Guid? QueryOptionalGuid(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var cmd = connection.CreateCommand();
        if (transaction is not null)
        {
            cmd.Transaction = transaction;
        }

        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value ?? System.DBNull.Value);
        }

        var result = cmd.ExecuteScalar();
        return result is string text && Guid.TryParse(text, out var guid) ? guid : null;
    }

    private static long QueryLong(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var cmd = connection.CreateCommand();
        if (transaction is not null)
        {
            cmd.Transaction = transaction;
        }

        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value ?? System.DBNull.Value);
        }

        var result = cmd.ExecuteScalar();
        return result is long longValue ? longValue : Convert.ToInt64(result ?? 0L);
    }
}
