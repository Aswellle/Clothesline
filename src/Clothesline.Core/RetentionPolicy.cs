namespace Clothesline.Core;

public sealed record RetentionOptions
{
    public int MaxEntries { get; init; } = ClipboardFormats.DefaultMaxEntries;
    public long TotalPayloadBudgetBytes { get; init; } = ClipboardFormats.DefaultTotalBudgetBytes;
    public int MaxPinned { get; init; } = ClipboardFormats.DefaultMaxPinned;
}

/// <summary>
/// Pure retention computation: unpinned entries beyond limits are evicted oldest-first
/// (by LastCopiedAtUtcMs); pinned entries are exempt up to MaxPinned.
/// </summary>
public static class RetentionPolicy
{
    /// <summary>
    /// Returns the ids to delete. <paramref name="entries"/> must be all entries
    /// in the store; eviction considers only unpinned ones.
    /// </summary>
    public static IReadOnlyList<Guid> ComputeEvictions(
        IReadOnlyList<ClipEntry> entries,
        RetentionOptions options)
    {
        var unpinned = entries
            .Where(e => !e.Pinned)
            .OrderBy(e => e.LastCopiedAtUtcMs)
            .ToList();

        var overEntries = Math.Max(0, entries.Count - options.MaxEntries);
        var overBytes = Math.Max(0, entries.Sum(e => e.PayloadBytes) - options.TotalPayloadBudgetBytes);

        var evict = new List<Guid>();
        if (overEntries == 0 && overBytes == 0)
        {
            return evict;
        }

        foreach (var entry in unpinned)
        {
            if (overEntries <= 0 && overBytes <= 0)
            {
                break;
            }

            evict.Add(entry.Id);
            overBytes -= entry.PayloadBytes;
            overEntries--;
        }

        return evict;
    }

    /// <summary>True when another pin is allowed (pinned entries below the cap).</summary>
    public static bool CanPin(IReadOnlyList<ClipEntry> entries, RetentionOptions options) =>
        entries.Count(e => e.Pinned) < options.MaxPinned;
}
