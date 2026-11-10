using Clothesline.Core;

namespace Clothesline.Windows;

/// <summary>
/// Outcome of one processed clipboard generation: the stored card on success,
/// or the admission decision otherwise. Contains no content.
/// </summary>
public sealed record CaptureOutcome(
    ClipEntry? Entry,
    ClipboardAdmissionDecision Decision,
    bool UserRelevantFailure,
    string? FailureCode);
