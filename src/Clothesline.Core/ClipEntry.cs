namespace Clothesline.Core;

/// <summary>Metadata for one allowed clipboard format stored with a clip.</summary>
public sealed record ClipFormatRecord(
    int FormatId,
    string FormatName,
    string RelativePath,
    long ByteLength,
    string Sha256);

/// <summary>
/// Persisted card entity. Payload bytes live in the payload store; this record
/// carries metadata, preview and format index only.
/// </summary>
public sealed class ClipEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>SHA-256 content fingerprint (kind + format names + payload bytes).</summary>
    public required string Fingerprint { get; set; }

    public ClipKind Kind { get; set; }

    /// <summary>Truncated card preview; not the source of truth for restore.</summary>
    public string? PreviewText { get; set; }

    /// <summary>Display info such as URL host or file count.</summary>
    public string? DisplayTitle { get; set; }

    /// <summary>Source process display name; fixed placeholder when unknown.</summary>
    public string SourceName { get; set; } = SourceUnknown;

    public string? SourceExecutable { get; set; }

    public long CopiedAtUtcMs { get; set; }

    public long LastCopiedAtUtcMs { get; set; }

    public bool Pinned { get; set; }

    public long PayloadBytes { get; set; }

    public string? ThumbnailRelativePath { get; set; }

    /// <summary>JSON array of file paths for Files kind.</summary>
    public string? FileListJson { get; set; }

    /// <summary>Locally OCR'd text of an image card (optional feature, docs/00 §5.2); searchable.</summary>
    public string? OcrText { get; set; }

    public IReadOnlyList<ClipFormatRecord> Formats { get; set; } = Array.Empty<ClipFormatRecord>();

    public const string SourceUnknown = "Unknown";
}
