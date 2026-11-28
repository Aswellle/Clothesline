namespace Clothesline.App;

/// <summary>
/// The shelf's hold state as a transition machine, so the event-ordering
/// traps found in live testing are locked by sequence tests instead of a
/// hand-maintained mirror of booleans in the window. The window forwards the
/// raw WPF events here; only the resulting <see cref="CountdownAllowed"/>
/// (and the hide deferral) is read back.
///
/// Traps this exists to keep fixed:
/// - Opening a card menu fires MouseLeave first, so the pointer flag flips
///   false exactly when the menu is the thing being read.
/// - WPF raises a popup ContextMenu's Closed event in the popup's own window,
///   so a window-level handler never sees it; only the menu's own Closed
///   (identity-checked against <see cref="_openMenu"/>) may release the hold.
/// - MessageBox.Show pumps the dispatcher, so timer ticks and hotkey commands
///   keep arriving while a confirmation is up: the countdown must pause and a
///   hide request must be deferred or the box loses its owner and falls
///   behind the foreground app.
/// - Holds are depth-counted: a confirmation owned by the search window
///   leaves the shelf interactive, so a second confirmation can nest, and
///   "set false" would release the outer one.
/// </summary>
public sealed class ShelfHoldState
{
    private int _modalHolds;
    private bool _hideRequested;
    private object? _openMenu;

    /// <summary>True while the pointer is over the shelf surface.</summary>
    public bool PointerOver { get; private set; }

    /// <summary>True while the status toast is sticky (persistent failure).</summary>
    public bool StickyToast { get; private set; }

    /// <summary>True while a card context menu is open.</summary>
    public bool ContextMenuOpen => _openMenu is not null;

    /// <summary>True while at least one modal confirmation holds the shelf.</summary>
    public bool ModalOpen => _modalHolds > 0;

    /// <summary>True when a hide was requested but had to be deferred.</summary>
    public bool HideDeferred => _hideRequested;

    public void PointerEntered() => PointerOver = true;

    public void PointerLeft() => PointerOver = false;

    public void ToastChanged(bool isSticky) => StickyToast = isSticky;

    /// <summary>Raised on this state machine when a modal scope disposal
    /// released the last hold and a hide was deferred meanwhile; the host
    /// should hide now. Instance event: a subscriber tracks its own machine
    /// instead of a static root that would pin host windows for the
    /// process lifetime.</summary>
    public event Action<ShelfHoldState>? ModalReleasedToEndDeferred;

    /// <summary>Opens the hold for a menu; only that menu instance may close it.</summary>
    public void MenuOpened(object menu)
    {
        _openMenu = menu;
        _hideRequested = false;
    }

    /// <summary>Closes the hold only if <paramref name="menu"/> is the one
    /// holding it — a late Closed from an already-replaced menu must not
    /// release the live menu's hold.</summary>
    public void MenuClosed(object menu)
    {
        if (ReferenceEquals(_openMenu, menu))
        {
            _openMenu = null;
        }
    }

    /// <summary>Returns a scope that holds the shelf for one modal
    /// confirmation; nesting is depth-counted. Dispose to release.</summary>
    public ModalScope BeginModal()
    {
        _modalHolds++;
        _hideRequested = false; // a fresh confirmation outranks a stale deferral
        return new ModalScope(this);
    }

    /// <summary>
    /// Requests a hide. While a menu or modal holds the shelf the request is
    /// remembered and replayed by <see cref="ReleaseDeferred"/>; the owner of
    /// a modal box must not vanish under it.
    /// </summary>
    /// <returns>True when the caller may hide now; false when deferred.</returns>
    public bool TryHide()
    {
        if (ContextMenuOpen || ModalOpen)
        {
            _hideRequested = true;
            return false;
        }

        _hideRequested = false;
        _openMenu = null;
        _modalHolds = 0; // the shelf is going away; no popup may outlive it
        PointerOver = false; // a hidden window gets no MouseLeave
        return true;
    }

    /// <summary>True when the auto-hide countdown may run.</summary>
    public bool CountdownAllowed(int autoHideSeconds, bool isShown) =>
        autoHideSeconds > 0 &&
        isShown &&
        !PointerOver &&
        !StickyToast &&
        !ContextMenuOpen &&
        !ModalOpen;

    /// <summary>Ends a modal hold; when it was the last one and a hide was
    /// deferred, the caller is told to hide now.</summary>
    /// <returns>True when a deferred hide should now run.</returns>
    private bool EndModal()
    {
        if (_modalHolds > 0)
        {
            _modalHolds--;
        }

        if (_modalHolds == 0 && _hideRequested && !ContextMenuOpen)
        {
            _hideRequested = false;
            return true;
        }

        return false;
    }

    public readonly struct ModalScope : IDisposable
    {
        private readonly ShelfHoldState _state;

        internal ModalScope(ShelfHoldState state) => _state = state;

        public void Dispose()
        {
            if (_state is not null && _state.EndModal())
            {
                _state.ModalReleasedToEndDeferred?.Invoke(_state);
            }
        }
    }
}
