using Microsoft.Data.Sqlite;

namespace Clothesline.Storage;

/// <summary>Resolved data directories for one store root.</summary>
public sealed record StoragePaths(string Root, string DatabaseFile, string Payloads, string Staging, string Thumbnails, string Logs)
{
    public static StoragePaths FromRoot(string root) => new(
        root,
        Path.Combine(root, "history.sqlite"),
        Path.Combine(root, "payloads"),
        Path.Combine(root, "staging"),
        Path.Combine(root, "thumbnails"),
        Path.Combine(root, "logs"));
}

/// <summary>Creates the data directory layout and verifies it is writable.</summary>
public static class StorageBootstrapper
{
    public static StoragePaths EnsureDirectories(string root)
    {
        var paths = StoragePaths.FromRoot(root);
        Directory.CreateDirectory(paths.Root);
        foreach (var dir in new[] { paths.Payloads, paths.Staging, paths.Thumbnails, paths.Logs })
        {
            Directory.CreateDirectory(dir);
        }

        // Verify write access with a probe file, then remove it.
        var probe = Path.Combine(paths.Root, ".write-probe");
        File.WriteAllText(probe, "ok");
        File.Delete(probe);
        return paths;
    }
}

/// <summary>
/// SQLite database with the documented PRAGMA configuration, schema migrations
/// via PRAGMA user_version and fail-closed behaviour on unknown future schemas.
/// </summary>
public sealed class SqliteDatabase
{
    public const int CurrentSchemaVersion = 2;

    private readonly string _databaseFile;

    public SqliteDatabase(string databaseFile)
    {
        _databaseFile = databaseFile;
    }

    public string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = _databaseFile,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Pooling = true,
    }.ToString();

    /// <summary>Creates or migrates the schema. Throws when the on-disk schema is newer.</summary>
    public void Initialize()
    {
        using var connection = OpenConnection();
        var version = GetUserVersion(connection);

        if (version > CurrentSchemaVersion)
        {
            throw new InvalidOperationException(
                $"Database schema version {version} is newer than the supported version {CurrentSchemaVersion}. " +
                "The application will not write to or rebuild this database.");
        }

        if (version < CurrentSchemaVersion)
        {
            ApplyMigrations(connection, version);
        }
    }

    public SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = """
                PRAGMA foreign_keys = ON;
                PRAGMA journal_mode = WAL;
                PRAGMA synchronous = NORMAL;
                PRAGMA busy_timeout = 3000;
                PRAGMA secure_delete = ON;
                """;
            pragma.ExecuteNonQuery();
        }

        return connection;
    }

    private static int GetUserVersion(SqliteConnection connection)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32((long)(cmd.ExecuteScalar() ?? 0L), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void ApplyMigrations(SqliteConnection connection, int fromVersion)
    {
        using var transaction = connection.BeginTransaction();
        try
        {
            if (fromVersion < 1)
            {
                Execute(connection, """
                    CREATE TABLE IF NOT EXISTS clips (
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
                    """, transaction);
                Execute(connection, "CREATE UNIQUE INDEX IF NOT EXISTS idx_clips_fingerprint ON clips(fingerprint);", transaction);
                Execute(connection, "CREATE INDEX IF NOT EXISTS idx_clips_last_copied ON clips(last_copied_at_utc);", transaction);
                Execute(connection, """
                    CREATE TABLE IF NOT EXISTS clip_formats (
                        clip_id TEXT NOT NULL REFERENCES clips(id) ON DELETE CASCADE,
                        format_id INTEGER NOT NULL,
                        format_name TEXT NOT NULL,
                        relative_path TEXT NOT NULL,
                        byte_length INTEGER NOT NULL,
                        sha256 TEXT NOT NULL,
                        PRIMARY KEY (clip_id, format_id, format_name)
                    );
                    """, transaction);
                Execute(connection, "CREATE TABLE IF NOT EXISTS settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);", transaction);
            }

            if (fromVersion < 2)
            {
                // v2: local OCR text of image cards (docs/00 §5.2 P2). Nullable;
                // rows keep working when the OCR feature never ran.
                Execute(connection, "ALTER TABLE clips ADD COLUMN ocr_text TEXT;", transaction);
            }

            Execute(connection, $"PRAGMA user_version = {CurrentSchemaVersion};", transaction);
            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    private static void Execute(SqliteConnection connection, string sql, SqliteTransaction transaction)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
