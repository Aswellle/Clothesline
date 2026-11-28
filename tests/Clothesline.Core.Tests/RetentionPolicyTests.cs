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

        // Limits govern the unpinned history: 3 unpinned against a limit of 2
        // evicts the single oldest unpinned entry; the pinned one stays.
        Assert.Single(evictions);
        Assert.Equal(entries[1].Id, evictions[0]);
        Assert.DoesNotContain(pinnedOld.Id, evictions);
    }

    [Fact]
    public void Pinned_payload_alone_over_budget_never_wipes_unpinned_history()
    {
        // Regression: with total-based accounting, 9 pinned images (288 MiB)
        // against a 256 MiB budget evicted every unpinned entry on every
        // capture and the store never converged. Pinned growth is governed by
        // MaxPinned, not by these limits.
        var entries = new List<ClipEntry>();
        for (var i = 0; i < 9; i++)
        {
            entries.Add(Entry(i, 32L * 1024 * 1024, pinned: true));
        }

        for (var i = 0; i < 10; i++)
        {
            entries.Add(Entry(100 + i, 1024));
        }

        var evictions = RetentionPolicy.ComputeEvictions(entries, new RetentionOptions
        {
            TotalPayloadBudgetBytes = 256L * 1024 * 1024,
        });

        Assert.Empty(evictions);
    }

    [Fact]
    public void Pinned_count_over_max_entries_never_wipes_unpinned_history()
    {
        var entries = new List<ClipEntry>();
        for (var i = 0; i < 60; i++)
        {
            entries.Add(Entry(i, 1, pinned: true));
        }

        for (var i = 0; i < 10; i++)
        {
            entries.Add(Entry(100 + i, 1));
        }

        var evictions = RetentionPolicy.ComputeEvictions(entries, new RetentionOptions { MaxEntries = 50 });

        Assert.Empty(evictions);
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
