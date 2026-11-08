namespace Clothesline.Core;

/// <summary>Admission outcome for one clipboard generation.</summary>
public enum ClipboardAdmissionDecision
{
    /// <summary>Generation passed privacy checks and contains supported formats.</summary>
    Accepted,

    /// <summary>A privacy marker (system, keyword or internal) rejected the generation.</summary>
    RejectedPrivate,

    /// <summary>No whitelisted format was present.</summary>
    RejectedUnsupported,

    /// <summary>Payload exceeded the format or total size limit.</summary>
    RejectedTooLarge,

    /// <summary>Clipboard sequence changed during capture; whole snapshot discarded.</summary>
    RaceDetected,

    /// <summary>Clipboard could not be opened or read within the bounded retry budget.</summary>
    ReadFailed,

    /// <summary>Capture is disabled globally (user pause) or the owner is excluded.</summary>
    RejectedDisabled,
}
