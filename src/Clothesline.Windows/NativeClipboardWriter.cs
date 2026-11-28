using System.Runtime.InteropServices;
using Clothesline.Core;

namespace Clothesline.Windows;

/// <summary>
/// Writes stored payloads back to the system clipboard.
/// Contract (docs/03 §5): all HGLOBALs are allocated and filled BEFORE
/// EmptyClipboard, so a payload problem can never wipe the user's clipboard;
/// after a successful SetClipboardData the handle belongs to the system and is
/// never freed by us. The internal marker makes our own listener ignore the
/// resulting generation.
/// </summary>
public sealed class NativeClipboardWriter : IClipboardWriter
{
    private static readonly int[] OpenRetryBackoffMs = { 10, 20, 40, 80, 160 };

    /// <summary>Provides the hidden window used as clipboard owner (docs/03 §5); re-evaluated per write so listener recovery is picked up.</summary>
    private readonly Func<IntPtr> _ownerWindowProvider;

    public NativeClipboardWriter(Func<IntPtr>? ownerWindowProvider = null)
    {
        _ownerWindowProvider = ownerWindowProvider ?? (() => IntPtr.Zero);
    }

    public async Task<ClipboardWriteResult> WriteAsync(StoredClipboardSnapshot snapshot, CancellationToken cancellationToken)
    {
        if (snapshot.Formats.Count == 0)
        {
            return new ClipboardWriteResult(false, "no-formats", NativeMethods.GetClipboardSequenceNumber());
        }

        // Heavy work stays off the UI thread.
        var result = await Task.Run(() => WriteCore(snapshot.Formats), cancellationToken).ConfigureAwait(false);
        return result;
    }

    private ClipboardWriteResult WriteCore(IReadOnlyList<ClipboardPayload> formats)
    {
        if (!OpenClipboardWithRetry(out var openError))
        {
            return new ClipboardWriteResult(false, $"open-failed:{openError}", NativeMethods.GetClipboardSequenceNumber());
        }

        var allocations = new List<(uint FormatId, IntPtr Handle)>();
        try
        {
            // Phase 1: allocate and fill every payload before touching clipboard content.
            foreach (var payload in formats)
            {
                var formatId = ResolveFormatId(payload.FormatId, payload.FormatName);
                var handle = AllocAndFill(payload.Data);
                if (handle == IntPtr.Zero)
                {
                    FreeAll(allocations);
                    return new ClipboardWriteResult(false, "global-alloc-failed", NativeMethods.GetClipboardSequenceNumber());
                }

                allocations.Add((formatId, handle));
            }

            // Internal marker so the listener ignores our own write-back.
            var markerId = NativeMethods.RegisterClipboardFormatW(ClipboardFormats.InternalMarker);
            var markerHandle = AllocAndFill(new byte[] { 0x31, 0, 0, 0 }); // "1" DWORD
            if (markerHandle == IntPtr.Zero)
            {
                FreeAll(allocations);
                return new ClipboardWriteResult(false, "global-alloc-failed", NativeMethods.GetClipboardSequenceNumber());
            }

            allocations.Add((markerId, markerHandle));

            // Phase 2: empty once, then hand every handle to the system.
            if (!NativeMethods.EmptyClipboard())
            {
                // The clipboard was not emptied; do not mix our handles into the
                // previous content. Free everything and report failure.
                FreeAll(allocations);
                allocations.Clear();
                return new ClipboardWriteResult(false, "empty-clipboard-failed", NativeMethods.GetClipboardSequenceNumber());
            }

            var anySuccess = false;
            for (var i = allocations.Count - 1; i >= 0; i--)
            {
                var (formatId, handle) = allocations[i];
                if (NativeMethods.SetClipboardData(formatId, handle) != IntPtr.Zero)
                {
                    // The system owns this handle now; drop it from the
                    // cleanup list immediately so a later failure can never
                    // free a handle that belongs to the clipboard.
                    allocations.RemoveAt(i);
                    anySuccess = true;
                }
                else
                {
                    // This handle was never handed to the system; free it.
                    allocations.RemoveAt(i);
                    NativeMethods.GlobalFree(handle);
                }
            }

            if (!anySuccess)
            {
                return new ClipboardWriteResult(false, "set-clipboard-data-failed", NativeMethods.GetClipboardSequenceNumber());
            }

            return new ClipboardWriteResult(true, null, NativeMethods.GetClipboardSequenceNumber());
        }
        finally
        {
            FreeAll(allocations);
            NativeMethods.CloseClipboard();
        }
    }

    private bool OpenClipboardWithRetry(out int lastError)
    {
        lastError = 0;
        for (var attempt = 0; attempt <= OpenRetryBackoffMs.Length; attempt++)
        {
            if (NativeMethods.OpenClipboard(_ownerWindowProvider()))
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

    private static uint ResolveFormatId(int formatId, string formatName)
    {
        if (formatId > 0 && formatId < 0xC000 && ClipboardPolicy.IsWhitelisted(formatName))
        {
            return (uint)formatId;
        }

        return NativeMethods.RegisterClipboardFormatW(formatName);
    }

    private static IntPtr AllocAndFill(byte[] data)
    {
        var handle = NativeMethods.GlobalAlloc(NativeMethods.GMEM_MOVEABLE, (nuint)Math.Max(data.Length, 1));
        if (handle == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var ptr = NativeMethods.GlobalLock(handle);
        if (ptr == IntPtr.Zero)
        {
            NativeMethods.GlobalFree(handle);
            return IntPtr.Zero;
        }

        try
        {
            Marshal.Copy(data, 0, ptr, data.Length);
        }
        finally
        {
            NativeMethods.GlobalUnlock(handle);
        }

        return handle;
    }

    private static void FreeAll(List<(uint FormatId, IntPtr Handle)> allocations)
    {
        foreach (var (_, handle) in allocations)
        {
            NativeMethods.GlobalFree(handle);
        }
    }
}
