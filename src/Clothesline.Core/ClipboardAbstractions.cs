namespace Clothesline.Core;

/// <summary>Raw bytes of one whitelisted clipboard format.</summary>
public sealed record ClipboardPayload(int FormatId, string FormatName, byte[] Data);

/// <summary>
/// Outcome of one bounded clipboard read attempt. The decision always covers the
/// whole generation; partial snapshots are never returned for Accepted.
/// </summary>
public sealed record ClipboardReadResult(
    ClipboardAdmissionDecision Decision,
    uint SequenceBefore,
    uint SequenceAfter,
    string SourceName,
    string? SourceExecutable,
    IReadOnlyList<ClipboardPayload> Payloads,
    string? FailureCode)
{
    public static ClipboardReadResult Failure(ClipboardAdmissionDecision decision, uint sequenceBefore, string failureCode) =>
        new(decision, sequenceBefore, sequenceBefore, ClipEntry.SourceUnknown, null, Array.Empty<ClipboardPayload>(), failureCode);
}

/// <summary>Reads the current clipboard generation; runs on the capture worker thread.</summary>
public interface IClipboardReader
{
    ClipboardReadResult ReadCurrent(uint expectedSequence, CancellationToken cancellationToken);
}

/// <summary>A validated, classified generation handed to the persistence layer.</summary>
public sealed record CapturedGeneration(
    uint Sequence,
    long CopiedAtUtcMs,
    string SourceName,
    string? SourceExecutable,
    IReadOnlyList<ClipboardPayload> Payloads)
{
    /// <summary>True for the startup catch-up read: if the content is already
    /// stored the card keeps its original timestamps and source — the user did
    /// not copy it again, the read only guarantees nothing was lost.</summary>
    public bool IsCatchUp { get; init; }
}

/// <summary>Persistence side of the capture pipeline (implemented by the App composition).</summary>
public interface IClipHistorySink
{
    /// <summary>Persists the generation; returns the card when one was created or refreshed.</summary>
    Task<ClipEntry?> CaptureAsync(CapturedGeneration generation, CancellationToken cancellationToken);
}
