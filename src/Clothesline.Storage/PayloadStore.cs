using System.Security.Cryptography;
using Clothesline.Core;

namespace Clothesline.Storage;

/// <summary>
/// Payload file store: staging directory, content-hash verification, atomic
/// same-volume rename into payloads/<guid>, deletion and orphan cleanup.
/// Relative paths are always app-internal; reads reject any traversal attempt.
/// </summary>
public sealed class PayloadStore : IPayloadStore
{
    private static readonly TimeSpan StagingMaxAge = TimeSpan.FromHours(24);

    private readonly string _root;
    public string PayloadsDirectory { get; }
    public string StagingDirectory { get; }

    public PayloadStore(StoragePaths paths)
    {
        _root = paths.Root;
        PayloadsDirectory = paths.Payloads;
        StagingDirectory = paths.Staging;
    }

    /// <summary>Writes each format into staging/<clipId>/ and returns the staged metadata.</summary>
    public IReadOnlyList<StagedFormat> StagePayloads(
        Guid clipId,
        IReadOnlyList<(int FormatId, string FormatName, byte[] Payload)> formats)
    {
        var stagingDir = Path.Combine(StagingDirectory, clipId.ToString("N"));
        Directory.CreateDirectory(stagingDir);

        var staged = new List<StagedFormat>(formats.Count);
        try
        {
            for (var i = 0; i < formats.Count; i++)
            {
                var (formatId, formatName, payload) = formats[i];
                var fileName = $"{i + 1:D4}-{SanitizeFileName(formatName)}.bin";
                var fullPath = Path.Combine(stagingDir, fileName);

                // Write and flush to disk (fsync) so a crash cannot leave a
                // half-written staged file behind the promotion rename.
                using (var stream = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(payload, 0, payload.Length);
                    stream.Flush(flushToDisk: true);
                }

                if (new FileInfo(fullPath).Length != payload.Length)
                {
                    throw new IOException($"Staged payload length mismatch for {fileName}.");
                }

                staged.Add(new StagedFormat(
                    formatId,
                    formatName,
                    MakeRelativePath(clipId, fileName),
                    payload.LongLength,
                    Convert.ToHexString(SHA256.HashData(payload))));
            }

            return staged;
        }
        catch
        {
            AbortStaging(clipId);
            throw;
        }
    }

    /// <summary>Atomically moves staging/<clipId> to payloads/<clipId> (same volume rename).</summary>
    public void PromoteStaging(Guid clipId)
    {
        var from = Path.Combine(StagingDirectory, clipId.ToString("N"));
        var to = Path.Combine(PayloadsDirectory, clipId.ToString("N"));
        if (!Directory.Exists(from))
        {
            throw new DirectoryNotFoundException($"Staging directory for {clipId} is missing.");
        }

        if (Directory.Exists(to))
        {
            throw new IOException($"Payload directory for {clipId} already exists.");
        }

        Directory.Move(from, to);
    }

    public void AbortStaging(Guid clipId)
    {
        var stagingDir = Path.Combine(StagingDirectory, clipId.ToString("N"));
        if (Directory.Exists(stagingDir))
        {
            Directory.Delete(stagingDir, recursive: true);
        }
    }

    public void DeletePayloads(Guid clipId)
    {
        var dir = Path.Combine(PayloadsDirectory, clipId.ToString("N"));
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>Deletes one stored payload file with the read path's traversal
    /// validation. Deletion callers used to combine the raw database value with
    /// the data root, which made a corrupted row an arbitrary-file-delete
    /// primitive; going through the resolver keeps one validation source.</summary>
    public void DeletePayloadFile(string relativePath)
    {
        try
        {
            var fullPath = ResolveFullPath(relativePath);
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            // Drop the per-clip directory once empty (same hygiene as before).
            var dir = Path.GetDirectoryName(fullPath);
            if (dir is not null && Directory.Exists(dir) &&
                !Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Best effort; the startup orphan sweep retries.
        }
    }

    /// <summary>Resolves a relative payload path safely and reads the bytes.</summary>
    public byte[] ReadPayload(string relativePath)
    {
        var fullPath = ResolveFullPath(relativePath);
        return File.ReadAllBytes(fullPath);
    }

    /// <summary>
    /// Resolves a thumbnail relative path to an absolute path anchored at the
    /// app data root; null when the path is missing, rooted or escapes the
    /// thumbnails directory.
    /// </summary>
    public string? ResolveThumbnailFullPath(string? relativePath)
    {
        var fileName = ExtractThumbnailFileName(relativePath);
        if (fileName is null)
        {
            return null;
        }

        var fullPath = Path.Combine(Path.GetDirectoryName(PayloadsDirectory)!, "thumbnails", fileName);
        return File.Exists(fullPath) ? fullPath : null;
    }

    /// <summary>
    /// Accepts the stored form "thumbnails\&lt;hash&gt;.png" as well as a bare file
    /// name, and rejects anything that could escape the thumbnails directory.
    /// </summary>
    private static string? ExtractThumbnailFileName(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
        {
            return null;
        }

        var normalized = relativePath.Replace('/', '\\').Trim();
        const string prefix = "thumbnails\\";
        if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[prefix.Length..];
        }

        if (normalized.Length == 0 ||
            normalized.Contains('\\') ||
            normalized.Contains("..", StringComparison.Ordinal) ||
            Path.GetFileName(normalized) != normalized)
        {
            return null;
        }

        foreach (var c in normalized)
        {
            if (Path.GetInvalidFileNameChars().Contains(c))
            {
                return null;
            }
        }

        return normalized;
    }

    /// <summary>
    /// Cheap availability check: the payload file exists with the expected
    /// length. Full SHA-256 verification happens at capture and restore time.
    /// </summary>
    public bool PayloadFileExists(string relativePath, long expectedLength)
    {
        try
        {
            var info = new FileInfo(ResolveFullPath(relativePath));
            return info.Exists && info.Length == expectedLength;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Validates length and SHA-256 of a stored payload; returns false when corrupt.</summary>
    public bool ValidatePayload(string relativePath, long expectedLength, string expectedSha256)
    {
        try
        {
            var fullPath = ResolveFullPath(relativePath);
            var info = new FileInfo(fullPath);
            if (!info.Exists || info.Length != expectedLength)
            {
                return false;
            }

            using var stream = info.OpenRead();
            var hash = Convert.ToHexString(SHA256.HashData(stream));
            return hash.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Startup hygiene: removes staging dirs older than the retention window,
    /// payload directories that no database row references and thumbnails that
    /// no clip references. Never touches anything outside this application's
    /// own directories. Each entry is best-effort: one file pinned by a
    /// scanner, indexer or sync client is skipped and retried next launch
    /// instead of failing the whole startup.
    /// </summary>
    public void CleanupOrphans(
        IReadOnlySet<Guid> knownClipIds,
        IReadOnlySet<string>? referencedThumbnails = null,
        Action<string>? onRemoved = null)
    {
        if (Directory.Exists(PayloadsDirectory))
        {
            foreach (var dir in Directory.EnumerateDirectories(PayloadsDirectory))
            {
                var name = Path.GetFileName(dir);
                if (!Guid.TryParseExact(name, "N", out var guid) || !knownClipIds.Contains(guid))
                {
                    TryDelete(dir, onRemoved);
                }
            }
        }

        if (Directory.Exists(StagingDirectory))
        {
            foreach (var dir in Directory.EnumerateDirectories(StagingDirectory))
            {
                var age = DateTimeOffset.UtcNow - Directory.GetLastWriteTimeUtc(dir);
                if (age > StagingMaxAge)
                {
                    TryDelete(dir, onRemoved);
                }
            }
        }

        var thumbnailsDir = Path.Combine(Path.GetDirectoryName(PayloadsDirectory)!, "thumbnails");
        if (Directory.Exists(thumbnailsDir))
        {
            foreach (var file in Directory.EnumerateFiles(thumbnailsDir))
            {
                var name = Path.GetFileName(file);
                if (referencedThumbnails is null || !referencedThumbnails.Contains(name))
                {
                    TryDelete(file, onRemoved);
                }
            }
        }
    }

    private static void TryDelete(string path, Action<string>? onRemoved)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else
            {
                File.Delete(path);
            }

            onRemoved?.Invoke(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Occupied by another process (scanner, indexer, sync client):
            // skip it and let the next launch retry.
        }
    }

    /// <summary>Deletes a thumbnail by its stored relative path; ignores unsafe names.</summary>
    public void DeleteThumbnail(string? relativePath)
    {
        var fileName = ExtractThumbnailFileName(relativePath);
        if (fileName is null)
        {
            return;
        }

        try
        {
            var fullPath = Path.Combine(Path.GetDirectoryName(PayloadsDirectory)!, "thumbnails", fileName);
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort; the startup sweep removes leftovers.
        }
    }

    private string MakeRelativePath(Guid clipId, string fileName) =>
        $"payloads{Path.DirectorySeparatorChar}{clipId:N}{Path.DirectorySeparatorChar}{fileName}";

    private string ResolveFullPath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) ||
            Path.IsPathRooted(relativePath) ||
            relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(segment => segment == ".." || segment == string.Empty))
        {
            throw new ArgumentException($"Unsafe payload path rejected: {LogSafePath(relativePath)}", nameof(relativePath));
        }

        // Stored payload paths always start with the payloads segment. Anchoring
        // to the DATA ROOT alone let a corrupted row name any file under it
        // (history.sqlite, logs\*) and have its bytes read out as a card payload.
        var segments = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (segments.Length < 2 || !segments[0].Equals("payloads", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"Payload path is not under the payloads directory: {LogSafePath(relativePath)}",
                nameof(relativePath));
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(Path.Combine(_root, relativePath));
        }
        catch (NotSupportedException ex)
        {
            // Path-format failures (e.g. embedded colons) are unsafe paths by
            // the same contract — normalize to the documented exception type
            // so callers only ever need to handle ArgumentException.
            throw new ArgumentException(
                $"Unsafe payload path rejected: {LogSafePath(relativePath)}",
                nameof(relativePath), ex);
        }

        var payloadsFull = Path.GetFullPath(PayloadsDirectory);
        if (!fullPath.StartsWith(payloadsFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Payload path escapes the payloads directory: {LogSafePath(relativePath)}", nameof(relativePath));
        }

        return fullPath;
    }

    private static string LogSafePath(string relativePath) =>
        $"[len={relativePath?.Length ?? 0}]";

    private static string SanitizeFileName(string formatName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new System.Text.StringBuilder(formatName.Length);
        foreach (var c in formatName)
        {
            builder.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        }

        return builder.ToString();
    }
}
