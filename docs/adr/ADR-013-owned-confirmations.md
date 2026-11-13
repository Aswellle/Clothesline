# ADR-013: Owned confirmations and hold semantics for the topmost, non-activating shelf

Date: 2026-11-13
Status: Accepted

## Context

The shelf is a topmost `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` window. It never
becomes the foreground window, and `MessageBox.Show` without an owner places
its box relative to the *foreground* app — behind the shelf and anything else
topmost. Live testing found the concrete failure: "清空未置顶历史" opened its
confirmation behind the foreground app, the user never saw it, and the action
silently never ran.

Three WPF behaviours make the fix non-obvious, all found live:

1. Opening a popup `ContextMenu` first fires `MouseLeave` on the shelf — the
   pointer-over hold flips false exactly when the menu is the thing being read.
2. The popup raises `Closed` inside its own window; a window-level
   `ContextMenuClosing` handler never fires. Only the menu's own `Closed`
   event is a reliable release signal.
3. `MessageBox.Show` pumps the dispatcher. Timer ticks and hotkey commands
   keep arriving while the box is up, so an auto-hide countdown or a reflexive
   hotkey can hide the shelf under its own box — and hiding the owner hides
   the owned box with it (Win32 `ShowWindow` semantics), resurrecting the
   original symptom.

The menu resource is `x:Shared="False"`, so every right-click builds a new
`ContextMenu`; a late `Closed` from a replaced instance must not release the
hold of the live one.

## Options

(a) Keep per-case flags in the window (`_contextMenuOpen`, `_modalHold` booleans).
(b) A hold state machine (`ShelfHoldState`) owned by the window, with
    identity-checked menu holds, depth-counted modal holds, and deferred hides.
(c) Disable auto-hide entirely while any popup exists.

## Decision

(b). The window forwards raw WPF events to `ShelfHoldState`:

- `MenuOpened(menu)` / `MenuClosed(menu)` — reference-equality guarded.
- `BeginModal()` returns a disposable scope; `_modalHolds` is a depth counter,
  so nested confirmations (possible when the box is owned by the search window,
  which disables only the search window) release in order.
- `TryHide()` — while any hold is open the request is recorded
  (`_hideRequested`) and replayed when the last hold releases; hiding resets
  the pointer flag because a hidden window receives no `MouseLeave`.
- `CountdownAllowed(seconds, isShown)` is the only input to the auto-hide timer.

Confirmation ownership is a pure decision (`App.ChooseConfirmOwner`):
search window before shelf, a window still fading out never qualifies, no
owner is expressible. The box is owned by that window, so it inherits
Topmost and stays above the shelf; the shelf takes a modal scope for the
duration (`HoldForModal`, `using`).

## Consequences

- The auto-hide countdown can never run under a menu or a modal box.
- A hotkey or tray hide during a confirmation is deferred, not dropped: the
  user gets the toggle they asked for after answering.
- The event sequences are locked by `ShelfHoldStateTests` (menu-open →
  MouseLeave ordering, nested modal, late-Closed identity, deferred hide
  replay); the precedence rule by `ConfirmOwnerTests`.
- `HideShelf` is no longer unconditional; callers that need "hide now
  regardless" (app shutdown) must close windows rather than toggle the shelf.
