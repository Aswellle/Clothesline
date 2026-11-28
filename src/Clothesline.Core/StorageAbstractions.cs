namespace Clothesline.Core;

/// <summary>Metadata for one staged format file (payload store contract).</summary>
public sealed record StagedFormat(int FormatId, string FormatName, string RelativePath, long ByteLength, string Sha256);

/// <summary>Thumbnail generation result (relative path inside the app data root).</summary>
public sealed record ThumbnailResult(string RelativePath, int PixelWidth, int PixelHeight);

/// <summary>Metadata + payload repository contract (implemented by the storage layer).</summary>
public interface IClipRepository
{
    void InsertWithFormats(ClipEntry entry);
    Guid UpsertByFingerprint(ClipEntry entry);
    ClipEntry? FindByFingerprint(string fingerprint);
    ClipEntry? GetById(Guid id);
    IReadOnlyList<ClipEntry> GetRecent(int limit);
    IReadOnlyList<ClipEntry> GetAll();
    void SetPinned(Guid id, bool pinned);
    (IReadOnlyList<string> Paths, string? ThumbnailPath) Delete(Guid id);
    /// <summary>Deletes every unpinned entry. <c>PayloadCount</c> counts
    /// payload files (a card with several formats yields several), and the
    /// paths are what the caller must delete from disk.</summary>
    (int PayloadCount, IReadOnlyList<string> PayloadPaths, IReadOnlyList<string> ThumbnailPaths) ClearUnpinned();
    IReadOnlyList<(Guid Id, IReadOnlyList<string> Paths, string? ThumbnailPath)> ApplyRetention(RetentionOptions options);
    IReadOnlySet<Guid> GetAllIds();
    long GetTotalPayloadBytes();

    /// <summary>Stores (or clears) locally recognised OCR text of an image card.</summary>
    void SetOcrText(Guid id, string? ocrText);

    /// <summary>
    /// True when any stored clip still references the given thumbnail file.
    /// Thumbnails are named by content hash and can be shared by several
    /// rows, so per-row cleanup must not delete a file another card still uses.
    /// </summary>
    bool IsThumbnailReferenced(string? thumbnailRelativePath);
}

/// <summary>Payload file store contract (implemented by the storage layer).</summary>
public interface IPayloadStore
{
    IReadOnlyList<StagedFormat> StagePayloads(Guid clipId, IReadOnlyList<(int FormatId, string FormatName, byte[] Payload)> formats);
    void PromoteStaging(Guid clipId);
    void AbortStaging(Guid clipId);
    void DeletePayloads(Guid clipId);
    void DeleteThumbnail(string? relativePath);

    /// <summary>
    /// Deletes one payload file by its stored relative path, applying the same
    /// traversal validation as the read path — database rows must never turn
    /// into arbitrary file deletion. Best effort: failures are swallowed.
    /// </summary>
    void DeletePayloadFile(string relativePath);

    byte[] ReadPayload(string relativePath);
    bool ValidatePayload(string relativePath, long expectedLength, string expectedSha256);
    bool PayloadFileExists(string relativePath, long expectedLength);
    string? ResolveThumbnailFullPath(string? relativePath);
    void CleanupOrphans(
        IReadOnlySet<Guid> knownClipIds,
        IReadOnlySet<string>? referencedThumbnails = null,
        Action<string>? onRemoved = null);
}

/// <summary>Thumbnail creation contract (implemented by the App layer, WPF decoding).</summary>
public interface IThumbnailProvider
{
    /// <summary>Creates a thumbnail for a validated image payload; null when impossible.</summary>
    ThumbnailResult? TryCreate(ClipboardPayload payload, int width, int height, string contentHash);
}

/// <summary>OCR result for one image payload (docs/00 §5.2 P2: OCR 图片文字搜索).</summary>
public sealed record OcrRecognition(string Text, string LanguageTag);

/// <summary>
/// Local OCR contract. Implementations run entirely on-device; when the machine
/// has no OCR language pack the provider reports unavailable and callers must
/// degrade gracefully without touching the capture chain.
/// </summary>
public interface IOcrProvider
{
    /// <summary>True when at least one OCR language is installed on this machine.</summary>
    bool IsAvailable { get; }

    /// <summary>Recognises text in a PNG image; null when OCR is unavailable or nothing was read.</summary>
    Task<OcrRecognition?> RecognizeAsync(byte[] pngBytes, CancellationToken cancellationToken);
}
