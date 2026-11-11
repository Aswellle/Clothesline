using Clothesline.App.ViewModels;
using Clothesline.Core;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>
/// Visible-strip maintenance for the shelf: pinned-first ordering, the
/// 60-card visibility window, and promote-on-remove. Pure collection logic —
/// no WPF types are touched.
/// </summary>
public class ClotheslineViewModelTests
{
    private static ClipEntry Entry(int marker, bool pinned = false) => new()
    {
        Fingerprint = $"fp-{marker}-{Guid.NewGuid():N}",
        Kind = ClipKind.Text,
        PreviewText = $"card-{marker}",
        DisplayTitle = $"card-{marker}",
        Pinned = pinned,
        LastCopiedAtUtcMs = marker,
    };

    private static ClotheslineViewModel CreateVm() => new(
        _ => true,
        _ => null,
        () => DisplayOptions.Default);

    /// <summary>A fresh entry carrying the same identity (re-copy / pin refresh).</summary>
    private static ClipEntry SameId(ClipEntry source, bool pinned = false, string? fingerprint = null) => new()
    {
        Id = source.Id,
        Fingerprint = fingerprint ?? source.Fingerprint,
        Kind = source.Kind,
        PreviewText = source.PreviewText,
        DisplayTitle = source.DisplayTitle,
        Pinned = pinned,
        LastCopiedAtUtcMs = source.LastCopiedAtUtcMs,
    };

    private static void Apply(ClotheslineViewModel vm, ClipEntry entry) => vm.ApplyCaptured(entry);

    [Fact]
    public void Cards_order_is_pinned_first_then_newest_first()
    {
        var vm = CreateVm();
        Apply(vm, Entry(1));
        Apply(vm, Entry(2));
        Apply(vm, Entry(3, pinned: true));

        var ids = vm.VisibleCards.Select(c => c.PreviewText).ToList();
        Assert.Equal(new[] { "card-3", "card-2", "card-1" }, ids);
    }

    [Fact]
    public void Re_copy_moves_the_existing_card_without_duplicating_it()
    {
        var vm = CreateVm();
        var first = Entry(1);
        Apply(vm, first);
        Apply(vm, Entry(2));

        Apply(vm, SameId(first)); // dedupe by id

        Assert.Equal(2, vm.VisibleCards.Count);
        Assert.Equal("card-1", vm.VisibleCards[0].PreviewText);
        Assert.Equal(1, vm.Cards.Count(c => c.Id == first.Id));
    }

    [Fact]
    public void Visible_window_caps_at_60_and_evicts_the_oldest()
    {
        var vm = CreateVm();
        for (var i = 1; i <= 61; i++)
        {
            Apply(vm, Entry(i));
        }

        Assert.Equal(60, vm.VisibleCards.Count);
        Assert.Equal("card-61", vm.VisibleCards[0].PreviewText);
        Assert.Equal("card-2", vm.VisibleCards[^1].PreviewText);
        Assert.DoesNotContain(vm.VisibleCards, c => c.PreviewText == "card-1");
    }

    [Fact]
    public void New_capture_after_the_cap_is_visible_and_evicts_the_oldest()
    {
        var vm = CreateVm();
        for (var i = 1; i <= 61; i++)
        {
            Apply(vm, Entry(i));
        }

        Apply(vm, Entry(62)); // the H1 regression: capture #62 must surface

        Assert.Equal(60, vm.VisibleCards.Count);
        Assert.Equal("card-62", vm.VisibleCards[0].PreviewText);
        Assert.Contains(vm.VisibleCards, c => c.PreviewText == "card-3");
        Assert.DoesNotContain(vm.VisibleCards, c => c.PreviewText == "card-2");
    }

    [Fact]
    public void Removing_a_visible_card_promotes_the_first_hidden_one()
    {
        var vm = CreateVm();
        var newest = Entry(61);
        for (var i = 1; i <= 60; i++)
        {
            Apply(vm, Entry(i));
        }

        Apply(vm, newest); // strip now holds 61..2; card-1 is hidden

        vm.Remove(newest.Id);

        Assert.Equal(60, vm.VisibleCards.Count);
        Assert.Contains(vm.VisibleCards, c => c.PreviewText == "card-1");
        Assert.Equal("card-60", vm.VisibleCards[0].PreviewText);
    }

    [Fact]
    public void Removing_a_card_beyond_the_window_leaves_the_strip_alone()
    {
        var vm = CreateVm();
        var hidden = Entry(0);
        for (var i = 1; i <= 61; i++)
        {
            Apply(vm, Entry(i));
        }

        // card-0 is long evicted from the strip; removing it is strip-neutral.
        Apply(vm, SameId(hidden, fingerprint: "fp-0-again")); // re-apply lands beyond the window
        vm.Remove(hidden.Id);

        Assert.Equal(60, vm.VisibleCards.Count);
        Assert.DoesNotContain(vm.VisibleCards, c => c.PreviewText == "card-0");
    }

    [Fact]
    public void Pinning_a_visible_card_moves_it_to_the_strip_front()
    {
        var vm = CreateVm();
        var entries = Enumerable.Range(1, 5).Select(i => Entry(i)).ToList();
        foreach (var entry in entries)
        {
            Apply(vm, entry);
        }

        Apply(vm, SameId(entries[4], pinned: true)); // pin refresh re-inserts at the front

        Assert.Equal("card-5", vm.VisibleCards[0].PreviewText);
        Assert.Equal(5, vm.VisibleCards.Count);
    }
}
