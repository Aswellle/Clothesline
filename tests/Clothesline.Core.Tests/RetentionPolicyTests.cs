using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class RetentionPolicyTests
{
    private static ClipEntry Entry(long lastCopiedMs, long bytes, bool pinned = false) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        LastCopiedAtUtcMs = lastCopiedMs,
        CopiedAtUtcMs = lastCopiedMs,
        PayloadBytes = bytes,
        Pinned = pinned,
    };

    [Fact]
    public void Under_limits_no_eviction()
    {
        var entries = new[] { Entry(1, 10), Entry(2, 10), Entry(3, 10) };

        var evictions = RetentionPolicy.ComputeEvictions(entries, new RetentionOptions());

        Assert.Empty(evictions);
    }

    [Fact]
    public void Entry_overflow_evicts_oldest_unpinned_first()
    {
        var entries = new[]
        {
            Entry(1, 10), Entry(2, 10), Entry(3, 10), Entry(4, 10),
        };

        var evictions = RetentionPolicy.ComputeEvictions(entries, new RetentionOptions { MaxEntries = 2 });

        Assert.Equal(2, evictions.Count);
        Assert.Equal(entries[0].Id, evictions[0]); // oldest last_copied
        Assert.Equal(entries[1].Id, evictions[1]);
    }

    [Fact]
    public void Pinned_entries_are_exempt_from_eviction()
    {
        var pinnedOld = Entry(1, 10, pinned: true);
        var entries = new[]
        {
            pinnedOld, Entry(2, 10), Entry(3, 10), Entry(4, 10),
        };

        var evictions = RetentionPolicy.ComputeEvictions(entries, new RetentionOptions { MaxEntries = 2 });

        Assert.Equal(2, evictions.Count);
        Assert.DoesNotContain(pinnedOld.Id, evictions);
    }

    [Fact]
    public void Byte_budget_evicts_until_within_budget()
    {
        var entries = new[]
        {
            Entry(1, 60), Entry(2, 60), Entry(3, 60),
        };

        var evictions = RetentionPolicy.ComputeEvictions(entries, new RetentionOptions { TotalPayloadBudgetBytes = 100 });

        Assert.Equal(2, evictions.Count); // 60+60 >= 100
        Assert.Equal(entries[0].Id, evictions[0]);
        Assert.Equal(entries[1].Id, evictions[1]);
    }

    [Fact]
    public void All_pinned_entries_are_never_evicted()
    {
        var entries = new[]
        {
            Entry(1, 200, pinned: true), Entry(2, 200, pinned: true),
        };

        var evictions = RetentionPolicy.ComputeEvictions(entries, new RetentionOptions { MaxEntries = 1, TotalPayloadBudgetBytes = 10 });

        Assert.Empty(evictions);
    }

    [Fact]
    public void Pin_cap_blocks_more_pins()
    {
        var entries = Enumerable.Range(0, 3).Select(_ => Entry(1, 1, pinned: true)).ToList();

        Assert.False(RetentionPolicy.CanPin(entries, new RetentionOptions { MaxPinned = 3 }));
        Assert.True(RetentionPolicy.CanPin(entries, new RetentionOptions { MaxPinned = 4 }));
    }
}
