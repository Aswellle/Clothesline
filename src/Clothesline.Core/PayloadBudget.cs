namespace Clothesline.Core;

/// <summary>
/// Bounded size accumulator for one clipboard generation: per-format limits
/// are checked by the reader; this additionally enforces the per-entry total
/// payload budget (docs/04 §6, default 32 MiB). Single-threaded use.
/// </summary>
public sealed class PayloadBudget
{
    private long _used;

    public long Used => _used;

    public long Remaining => Math.Max(0, ClipboardFormats.MaxTotalPayloadBytes - _used);

    public bool CanAccept(long bytes) =>
        bytes >= 0 && _used + bytes <= ClipboardFormats.MaxTotalPayloadBytes;

    public void Accept(long bytes)
    {
        if (bytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bytes));
        }

        _used += bytes;
    }
}
