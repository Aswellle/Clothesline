using Clothesline.App;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>
/// Event-sequence coverage for the shelf hold machine. The regressions this
/// guards were found live: the shelf hid under its own popups because a
/// hand-maintained boolean could not express "the pointer left, but the menu
/// is the thing being read" or "a confirmation is nested".
/// </summary>
public class ShelfHoldStateTests
{
    private static ShelfHoldState Resting(int seconds = 8) => new();

    [Fact]
    public void A_resting_shelf_runs_its_countdown()
    {
        var holds = Resting();
        Assert.True(holds.CountdownAllowed(8, isShown: true));
    }

    [Fact]
    public void Hovering_holds_the_shelf()
    {
        var holds = Resting();
        holds.PointerEntered();
        Assert.False(holds.CountdownAllowed(8, isShown: true));
    }

    [Fact]
    public void A_sticky_toast_holds_the_shelf_until_dismissed()
    {
        var holds = Resting();
        holds.ToastChanged(isSticky: true);
        Assert.False(holds.CountdownAllowed(8, isShown: true));
        holds.ToastChanged(isSticky: false);
        Assert.True(holds.CountdownAllowed(8, isShown: true));
    }

    [Fact]
    public void Opening_a_menu_holds_the_shelf_after_the_pointer_leaves()
    {
        var holds = Resting();
        holds.PointerEntered();

        var menu = new object();
        holds.MenuOpened(menu);
        holds.PointerLeft(); // WPF fires MouseLeave when the popup takes the pointer

        Assert.False(holds.CountdownAllowed(8, isShown: true));
    }

    [Fact]
    public void A_hidden_shelf_never_counts_down_and_the_pointer_flag_resets()
    {
        var holds = Resting();
        holds.PointerEntered();

        Assert.True(holds.TryHide()); // hiding while hovering is allowed

        Assert.False(holds.CountdownAllowed(8, isShown: false));
        Assert.False(holds.PointerOver); // a hidden window gets no MouseLeave
    }

    [Fact]
    public void Non_positive_intervals_never_arm()
    {
        var holds = Resting();
        Assert.False(holds.CountdownAllowed(0, isShown: true));
        Assert.False(holds.CountdownAllowed(-1, isShown: true));
    }

    [Fact]
    public void A_late_Closed_from_a_replaced_menu_does_not_release_the_live_hold()
    {
        var holds = Resting();
        var stale = new object();
        var live = new object();
        holds.MenuOpened(stale);
        holds.MenuOpened(live); // second right-click replaced the popup

        holds.MenuClosed(stale); // the old menu's Closed arrives late

        Assert.True(holds.ContextMenuOpen);
        Assert.False(holds.CountdownAllowed(8, isShown: true));

        holds.MenuClosed(live);
        Assert.False(holds.ContextMenuOpen);
        Assert.True(holds.CountdownAllowed(8, isShown: true));
    }

    [Fact]
    public void A_modal_hold_defers_a_hide_request_until_the_last_scope_releases()
    {
        var holds = Resting();
        var deferred = false;
        ShelfHoldState.ModalScope.ModalReleasedToEndDeferred += OnReleased;
        try
        {
            using (var outer = holds.BeginModal())
            {
                Assert.False(holds.TryHide()); // hotkey while the box is up
                Assert.True(holds.HideDeferred);

                using var inner = holds.BeginModal(); // search-owned box leaves shelf usable
                Assert.False(holds.TryHide());
                inner.Dispose(); // nested release must not replay the hide
                Assert.True(holds.HideDeferred);
            } // outer release replays it

            Assert.True(deferred);
            Assert.False(holds.HideDeferred);
            Assert.False(holds.ModalOpen);
        }
        finally
        {
            ShelfHoldState.ModalScope.ModalReleasedToEndDeferred -= OnReleased;
        }

        void OnReleased(ShelfHoldState s) => deferred = true;
    }

    [Fact]
    public void Hiding_after_a_modal_releases_knows_nothing_is_open()
    {
        var holds = Resting();
        var scope = holds.BeginModal();
        scope.Dispose();

        Assert.True(holds.TryHide());
    }

    [Fact]
    public void Disposing_a_scope_without_a_hold_is_harmless()
    {
        var holds = Resting();
        using (holds.BeginModal())
        {
        }

        using (holds.BeginModal())
        {
            using (holds.BeginModal())
            {
            }
        }

        Assert.False(holds.ModalOpen);
        Assert.True(holds.CountdownAllowed(8, isShown: true));
    }
}

/// <summary>Confirmation owner precedence (search outranks shelf; fading or
/// unloaded windows never qualify; none is expressible).</summary>
public class ConfirmOwnerTests
{
    [Theory]
    [InlineData(true, true, true, true, "search")]
    [InlineData(true, true, false, false, "search")]
    [InlineData(false, false, true, true, "shelf")]
    [InlineData(true, false, true, true, "shelf")] // search loaded but not visible
    [InlineData(true, true, true, false, "search")] // shelf fading: search still fine
    public void Precedence_follows_visibility_not_loading(
        bool searchLoaded, bool searchVisible, bool shelfLoaded, bool shelfVisible, string expected) =>
        Assert.Equal(expected, App.ChooseConfirmOwner(searchLoaded, searchVisible, shelfLoaded, shelfVisible));

    [Theory]
    [InlineData(true, false, true, false)] // shelf mid exit-fade must not own
    [InlineData(false, false, false, false)]
    public void A_fading_or_missing_shelf_yields_no_owner(
        bool searchLoaded, bool searchVisible, bool shelfLoaded, bool shelfVisible) =>
        Assert.Null(App.ChooseConfirmOwner(searchLoaded, searchVisible, shelfLoaded, shelfVisible));
}
