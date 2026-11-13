using Clothesline.App;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>Shelf auto-hide rules (docs/06 UX).</summary>
public class ShelfHoldPolicyTests
{
    [Fact]
    public void A_resting_shelf_runs_the_countdown()
    {
        Assert.True(ShelfHoldPolicy.ShouldArmCountdown(
            autoHideSeconds: 8, isShown: true, pointerOver: false,
            stickyToast: false, contextMenuOpen: false));
    }

    [Fact]
    public void Hovering_holds_the_shelf()
    {
        Assert.False(ShelfHoldPolicy.ShouldArmCountdown(8, true, pointerOver: true, false, false));
    }

    [Fact]
    public void A_sticky_failure_holds_the_shelf_until_dismissed()
    {
        Assert.False(ShelfHoldPolicy.ShouldArmCountdown(8, true, false, stickyToast: true, false));
    }

    [Fact]
    public void An_open_card_menu_holds_the_shelf_even_after_the_pointer_leaves()
    {
        // Live-found trap: opening the popup fires MouseLeave, so the pointer
        // flag is false exactly when the menu is the thing being read.
        Assert.False(ShelfHoldPolicy.ShouldArmCountdown(8, true, pointerOver: false, false, contextMenuOpen: true));
    }

    [Fact]
    public void A_hidden_shelf_never_counts_down()
    {
        Assert.False(ShelfHoldPolicy.ShouldArmCountdown(8, isShown: false, false, false, false));
    }

    [Fact]
    public void An_open_modal_confirmation_holds_the_shelf()
    {
        // The box is owned by the shelf: if the shelf hid on its countdown the
        // box would lose that owner and drop behind the foreground app.
        Assert.False(ShelfHoldPolicy.ShouldArmCountdown(8, true, false, false, false, modalOpen: true));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Never_arming_is_expressed_as_a_non_positive_interval(int seconds)
    {
        Assert.False(ShelfHoldPolicy.ShouldArmCountdown(seconds, true, false, false, false));
    }
}
