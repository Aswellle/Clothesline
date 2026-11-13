using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Clothesline.Core;

namespace Clothesline.Windows;

/// <summary>
/// Reads whitelisted formats out of the system clipboard with bounded retries,
/// privacy checks before any payload read, per-format size limits and a
/// before/after sequence race check. HGLOBALs from GetClipboardData are locked,
/// copied and unlocked — never freed (the system owns them).
/// </summary>
public sealed class NativeClipboardReader : IClipboardReader
{
    /// <summary>OpenClipboard retry backoff in milliseconds (docs/02 §Capture Worker).</summary>
    private static readonly int[] OpenRetryBackoffMs = { 10, 20, 40, 80, 160 };

    /// <summary>Intermediate outcome captured while the clipboard is open.</summary>
    private sealed record ReadOutcome(
        ClipboardAdmissionDecision Decision,
        uint SequenceBefore,
        uint SequenceAfter,
        uint OwnerPid,
        IReadOnlyList<ClipboardPayload> Payloads,
        string? FailureCode);

    public ClipboardReadResult ReadCurrent(uint expectedSequence, CancellationToken cancellationToken)
    {
        var before = NativeMethods.GetClipboardSequenceNumber();
        if (before != expectedSequence)
        {
            return new ClipboardReadResult(
                ClipboardAdmissionDecision.RaceDetected, before, before,
                ClipEntry.SourceUnknown, null, Array.Empty<ClipboardPayload>(), "stale-notification");
        }

        if (!OpenClipboardWithRetry(out var openError))
        {
            return ClipboardReadResult.Failure(ClipboardAdmissionDecision.ReadFailed, before, $"open-failed:{openError}");
        }

        ReadOutcome outcome;
        try
        {
            outcome = ReadWhileOpen(cancellationToken, before);
        }
        finally
        {
            NativeMethods.CloseClipboard();
        }

        // Process lookup happens only after the clipboard lock is released
        // (docs/03 §4: the lock is never held across slow work).
        var (name, executable) = ClipboardOwnerResolver.ResolveProcessName(outcome.OwnerPid);
        return new ClipboardReadResult(
            outcome.Decision, outcome.SequenceBefore, outcome.SequenceAfter,
            name, executable, outcome.Payloads, outcome.FailureCode);
    }

    private static ReadOutcome ReadWhileOpen(CancellationToken cancellationToken, uint before)
    {
        // Cheap owner identity capture only; name resolution is deferred. When the
        // clipboard has no owner window (common for delayed rendering or shell
        // proxies), fall back to the foreground window at capture time.
        var ownerPid = ClipboardOwnerResolver.ResolveOwnerPid();
        if (ownerPid == 0)
        {
            ownerPid = ForegroundTargetTracker.Capture().ProcessId;
        }

        // Privacy pass: names only, before any payload read.
        var formatNames = EnumerateFormatNames();
        var namesDecision = ClipboardPolicy.EvaluateFormatNames(formatNames.Present.Select(p => p.FormatName).ToList());
        if (namesDecision is { } earlyDecision)
        {
            return new ReadOutcome(
                earlyDecision, before, before, ownerPid, Array.Empty<ClipboardPayload>(),
                earlyDecision switch
                {
                    ClipboardAdmissionDecision.RejectedPrivate => "private-marker",
                    _ => "no-whitelisted-format",
                });
        }

        // CanIncludeInClipboardHistory value check (4-byte DWORD, fail closed).
        if (formatNames.CanIncludeInClipboardHistoryId is { } canIncludeId)
        {
            var verdict = ReadCanIncludeValue(canIncludeId);
            if (verdict is null or true)
            {
                // true => DWORD 0 rejects; null => unreadable fails closed.
                return new ReadOutcome(
                    ClipboardAdmissionDecision.RejectedPrivate, before, before, ownerPid,
                    Array.Empty<ClipboardPayload>(), "can-include-in-clipboard-history");
            }
        }

        // Payload reads: whitelisted formats only, bounded by per-format limits
        // and the per-generation total budget.
        var payloads = new List<ClipboardPayload>();
        var budget = new PayloadBudget();
        var tooLargeSeen = false;
        foreach (var (formatId, formatName) in formatNames.Present)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!ClipboardPolicy.IsWhitelisted(formatName))
            {
                continue;
            }

            var limit = ClipboardFormats.LimitFor(formatId, formatName);
            if (limit is null)
            {
                continue;
            }

            if (!TryReadFormat((uint)formatId, limit.Value, budget, out var data, out var readError))
            {
                if (readError == "too-large")
                {
                    tooLargeSeen = true;
                }

                continue;
            }

            if (data is not null)
            {
                // An over-limit file list must surface as a user-visible
                // rejection right here: if the unreadable HDROP were left to
                // the pipeline the generation would fall through to other
                // formats and fail silently (no card, no toast).
                if (formatId == ClipboardFormats.CfHDrop &&
                    !FileDropParser.TryParse(data, out _, out var parseError))
                {
                    var decision = parseError == "too many paths"
                        ? ClipboardAdmissionDecision.RejectedTooLarge
                        : ClipboardAdmissionDecision.RejectedUnsupported;
                    return new ReadOutcome(
                        decision, before, before, ownerPid, Array.Empty<ClipboardPayload>(),
                        parseError == "too many paths" ? "file-list-too-many-paths" : $"hdrop-unreadable:{parseError}");
                }

                payloads.Add(new ClipboardPayload(formatId, formatName, data));
            }
        }

        if (payloads.Count == 0)
        {
            var decision = tooLargeSeen
                ? ClipboardAdmissionDecision.RejectedTooLarge
                : ClipboardAdmissionDecision.RejectedUnsupported;
            return new ReadOutcome(
                decision, before, before, ownerPid, Array.Empty<ClipboardPayload>(),
                tooLargeSeen ? "payload-too-large" : "readable-formats-empty");
        }

        var after = NativeMethods.GetClipboardSequenceNumber();
        if (after != before)
        {
            return new ReadOutcome(
                ClipboardAdmissionDecision.RaceDetected, before, after, ownerPid,
                Array.Empty<ClipboardPayload>(), "sequence-changed-during-read");
        }

        return new ReadOutcome(
            ClipboardAdmissionDecision.Accepted, before, after, ownerPid, payloads, null);
    }

    private static bool OpenClipboardWithRetry(out int lastError)
    {
        lastError = 0;
        for (var attempt = 0; attempt <= OpenRetryBackoffMs.Length; attempt++)
        {
            if (NativeMethods.OpenClipboard(IntPtr.Zero))
            {
                return true;
            }

            lastError = Marshal.GetLastWin32Error();
            if (attempt < OpenRetryBackoffMs.Length)
            {
                Thread.Sleep(OpenRetryBackoffMs[attempt]);
            }
        }

        return false;
    }

    private static FormatInventory EnumerateFormatNames()
    {
        var present = new List<(int FormatId, string FormatName)>();
        var canIncludeId = default(uint?);

        var id = NativeMethods.EnumClipboardFormats(0);
        while (id != 0)
        {
            var name = FormatNameFor(id);
            present.Add(((int)id, name));

            if (name.Equals(ClipboardPolicy.CanIncludeInClipboardHistoryName, StringComparison.OrdinalIgnoreCase))
            {
                canIncludeId = id;
            }

            id = NativeMethods.EnumClipboardFormats(id);
        }

        return new FormatInventory(present, canIncludeId);
    }

    private sealed record FormatInventory(
        List<(int FormatId, string FormatName)> Present,
        uint? CanIncludeInClipboardHistoryId);

    /// <summary>
    /// Canonical name for standard ids; GetClipboardFormatNameW for registered formats.
    /// Unknown/unreadable ids get a stable placeholder and are never read.
    /// </summary>
    private static string FormatNameFor(uint id) => id switch
    {
        1 => "CF_TEXT",
        2 => "CF_BITMAP",
        8 => "CF_DIB",
        13 => "CF_UNICODETEXT",
        15 => "CF_HDROP",
        17 => "CF_DIBV5",
        _ when id >= 0xC000 => TryGetRegisteredName(id) ?? $"registered:{id}",
        _ => $"standard:{id}",
    };

    private static string? TryGetRegisteredName(uint id)
    {
        var buffer = new StringBuilder(256);
        var copied = NativeMethods.GetClipboardFormatNameW(id, buffer, buffer.Capacity);
        return copied > 0 ? buffer.ToString(0, copied) : null;
    }

    /// <summary>
    /// Reads the CanIncludeInClipboardHistory DWORD. Returns null (fail closed)
    /// when the payload is missing, not exactly 4 bytes or unreadable.
    /// </summary>
    private static bool? ReadCanIncludeValue(uint formatId)
    {
        var handle = NativeMethods.GetClipboardData(formatId);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        var size = (long)NativeMethods.GlobalSize(handle);
        if (size != 4)
        {
            return null;
        }

        var ptr = NativeMethods.GlobalLock(handle);
        if (ptr == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var bytes = new byte[4];
            Marshal.Copy(ptr, bytes, 0, 4);
            return ClipboardPolicy.EvaluateCanIncludeInClipboardHistory(bytes);
        }
        finally
        {
            NativeMethods.GlobalUnlock(handle);
        }
    }

    /// <summary>Copies one format's HGLOBAL into a bounded managed buffer.</summary>
    private static bool TryReadFormat(uint formatId, long limit, PayloadBudget budget, out byte[]? data, out string? error)
    {
        data = null;
        error = null;

        var handle = NativeMethods.GetClipboardData(formatId);
        if (handle == IntPtr.Zero)
        {
            error = "get-clipboard-data-failed";
            return false;
        }

        var size = (long)NativeMethods.GlobalSize(handle);
        if (size <= 0)
        {
            error = "global-size-zero";
            return false;
        }

        if (size > limit)
        {
            error = "too-large";
            return false;
        }

        if (!budget.CanAccept(size))
        {
            // The generation's total budget is exhausted (docs/04 §6).
            error = "too-large";
            return false;
        }

        var ptr = NativeMethods.GlobalLock(handle);
        if (ptr == IntPtr.Zero)
        {
            error = "global-lock-failed";
            return false;
        }

        try
        {
            var buffer = new byte[size];
            Marshal.Copy(ptr, buffer, 0, (int)size);
            data = buffer;
            budget.Accept(size);
            return true;
        }
        finally
        {
            NativeMethods.GlobalUnlock(handle);
        }
    }
}
