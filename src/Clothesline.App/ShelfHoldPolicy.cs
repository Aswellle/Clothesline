namespace Clothesline.App;

/// <summary>
/// When the shelf's auto-hide countdown may run. Kept pure so the ordering
/// traps found in live testing stay locked: opening a card menu moves the
/// pointer out of the window, so the pointer flag flips false and a naive
/// re-arm would start the countdown under the menu — and WPF raises the
/// menu's Closed event in its own popup window, so the hold flag has to be
/// cleared from the menu itself rather than from a window-level event. A
/// modal confirmation blocks the dispatcher, but its timer ticks still run,
/// so the shelf has to be held there too or it hides out from under the box.
/// </summary>
public static class ShelfHoldPolicy
{
    /// <summary>True when the countdown should be running.</summary>
    public static bool ShouldArmCountdown(
        int autoHideSeconds,
        bool isShown,
        bool pointerOver,
        bool stickyToast,
        bool contextMenuOpen,
        bool modalOpen = false) =>
        autoHideSeconds > 0 &&
        isShown &&
        !pointerOver &&
        !stickyToast &&
        !contextMenuOpen &&
        !modalOpen;
}
