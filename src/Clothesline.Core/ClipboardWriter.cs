using Clothesline.Core;

namespace Clothesline.Windows;

public sealed record StoredClipboardSnapshot(IReadOnlyList<ClipboardPayload> Formats);

public sealed record ClipboardWriteResult(bool Success, string? FailureCode, uint SequenceAfter);

/// <summary>Writes stored payloads back to the system clipboard.</summary>
public interface IClipboardWriter
{
    Task<ClipboardWriteResult> WriteAsync(StoredClipboardSnapshot snapshot, CancellationToken cancellationToken);
}
