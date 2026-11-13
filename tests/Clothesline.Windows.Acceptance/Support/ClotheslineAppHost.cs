using System.Diagnostics;
using System.IO;
using Microsoft.Data.Sqlite;

namespace Clothesline.Windows.Acceptance;

/// <summary>
/// Runs the real Clothesline.App.exe against an isolated data root with the
/// headless capture host (real listener → real pipeline → real SQLite), so tests
/// exercise the shipping process without touching the user's history.
/// </summary>
internal sealed class ClotheslineAppHost : IDisposable
{
    private readonly Process _process;
    private readonly string _readyFile;

    private ClotheslineAppHost(Process process, string dataRoot, string readyFile)
    {
        _process = process;
        DataRoot = dataRoot;
        _readyFile = readyFile;
    }

    public string DataRoot { get; }

    public string DatabaseFile => Path.Combine(DataRoot, "history.sqlite");

    public static ClotheslineAppHost Start(string dataRoot, string appExePath)
    {
        Directory.CreateDirectory(dataRoot);
        var readyFile = Path.Combine(dataRoot, ".e2e-ready");
        if (File.Exists(readyFile))
        {
            File.Delete(readyFile);
        }

        var startInfo = new ProcessStartInfo(appExePath)
        {
            UseShellExecute = false,
            CreateNoWindow = false,
            WorkingDirectory = Path.GetDirectoryName(appExePath)!,
        };
        startInfo.ArgumentList.Add("--e2e-headless");
        startInfo.ArgumentList.Add("--data-root");
        startInfo.ArgumentList.Add(dataRoot);
        startInfo.ArgumentList.Add("--e2e-ready");
        startInfo.ArgumentList.Add(readyFile);
        startInfo.Environment["CLOTHESLINE_DATA_ROOT"] = dataRoot;

        var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start Clothesline.App.exe.");
        var host = new ClotheslineAppHost(process, dataRoot, readyFile);
        host.WaitUntilReady(TimeSpan.FromSeconds(20));
        return host;
    }

    private void WaitUntilReady(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (_process.HasExited)
            {
                throw new InvalidOperationException(
                    $"Clothesline host exited during startup (code {_process.ExitCode}).");
            }

            if (File.Exists(_readyFile))
            {
                return;
            }

            Thread.Sleep(50);
        }

        throw new TimeoutException("Clothesline host did not signal readiness.");
    }

    public void Dispose()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(10_000);
            }
        }
        catch (InvalidOperationException)
        {
        }
        finally
        {
            _process.Dispose();
        }
    }

    public SqliteConnection OpenDatabase()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = DatabaseFile,
            Mode = SqliteOpenMode.ReadWrite,
        }.ToString());
        connection.Open();
        return connection;
    }

    public int CountClips()
    {
        using var connection = OpenDatabase();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM clips;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public QueryRow? Single()
    {
        using var connection = OpenDatabase();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT kind, preview_text, display_title, source_name, pinned,
                   payload_bytes, thumbnail_relative_path, file_list_json, fingerprint,
                   ocr_text, last_copied_at_utc
            FROM clips ORDER BY last_copied_at_utc DESC LIMIT 1;
            """;
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new QueryRow(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3),
                reader.GetInt64(4) != 0,
                reader.GetInt64(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetString(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.GetInt64(10))
            : null;
    }

    public IReadOnlyList<QueryRow> AllRows()
    {
        using var connection = OpenDatabase();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT kind, preview_text, display_title, source_name, pinned,
                   payload_bytes, thumbnail_relative_path, file_list_json, fingerprint,
                   ocr_text
            FROM clips ORDER BY last_copied_at_utc DESC;
            """;
        using var reader = cmd.ExecuteReader();
        var rows = new List<QueryRow>();
        while (reader.Read())
        {
            rows.Add(new QueryRow(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3),
                reader.GetInt64(4) != 0,
                reader.GetInt64(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetString(8),
                reader.IsDBNull(9) ? null : reader.GetString(9)));
        }

        return rows;
    }

    public IReadOnlyList<string> FormatNamesOf(string fingerprint)
    {
        using var connection = OpenDatabase();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT f.format_name FROM clip_formats f
            JOIN clips c ON c.id = f.clip_id
            WHERE c.fingerprint = $fp ORDER BY f.format_name;
            """;
        cmd.Parameters.AddWithValue("$fp", fingerprint);
        using var reader = cmd.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    /// <summary>Waits until the predicate sees the expected DB state.</summary>
    public bool WaitFor(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if (condition())
                {
                    return true;
                }
            }
            catch (SqliteException)
            {
                // WAL contention while the host writes: retry.
            }

            Thread.Sleep(60);
        }

        return condition();
    }

    public bool WaitForClipCount(int expected, TimeSpan? timeout = null) =>
        WaitFor(() => CountClips() == expected, timeout);

    /// <summary>
    /// Polls the host's decision log until a line containing <paramref name="text"/>
    /// appears. The log carries decision codes only, so asserting a code here
    /// proves the user-visible failure path ran without ever touching content.
    /// </summary>
    public bool WaitForLogLine(string text, TimeSpan? timeout = null)
    {
        var log = Path.Combine(DataRoot, "logs", "clothesline.log");
        return WaitFor(() =>
        {
            try
            {
                return File.Exists(log) && File.ReadLines(log).Any(line => line.Contains(text));
            }
            catch (IOException)
            {
                return false; // log flush in progress
            }
        }, timeout);
    }

    public sealed record QueryRow(
        string Kind,
        string? PreviewText,
        string? DisplayTitle,
        string SourceName,
        bool Pinned,
        long PayloadBytes,
        string? ThumbnailRelativePath,
        string? FileListJson,
        string Fingerprint,
        string? OcrText = null,
        long LastCopiedAtUtcMs = 0);
}
