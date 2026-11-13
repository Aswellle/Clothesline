namespace Clothesline.Core;

/// <summary>
/// Places the drag ghost so it sticks beside the cursor and flips to the other
/// side before it would leave the cursor's monitor — the same below-right /
/// flip behaviour a shell drag image has. All values are physical pixels; the
/// caller converts the result to DIPs with the monitor's DPI scale.
/// </summary>
public static class DragGhostPlacement
{
    /// <summary>Gap between the cursor hotspot and the ghost's near corner.</summary>
    public const int CursorOffsetX = 18;
    public const int CursorOffsetY = 20;

    private const int ScreenMargin = 4;

    /// <summary>
    /// Returns the ghost's top-left in physical pixels for a cursor on the
    /// given monitor. The monitor rectangle must be the full monitor, not the
    /// work area: a drag ghost is feedback, not a window to avoid the tray.
    /// </summary>
    public static (int X, int Y) Position(
        int cursorX,
        int cursorY,
        int ghostWidth,
        int ghostHeight,
        int monitorLeft,
        int monitorTop,
        int monitorWidth,
        int monitorHeight)
    {
        // Prefer below-right of the hotspot, like a shell drag image.
        var x = cursorX + CursorOffsetX;
        var y = cursorY + CursorOffsetY;

        // Flip to the left / above when the ghost would leave this monitor.
        if (x + ghostWidth > monitorLeft + monitorWidth)
        {
            x = cursorX - CursorOffsetX - ghostWidth;
        }

        if (y + ghostHeight > monitorTop + monitorHeight)
        {
            y = cursorY - CursorOffsetY - ghostHeight;
        }

        // Clamp inside the monitor even when the ghost is bigger than it —
        // the range guard keeps the clamp valid instead of throwing.
        var maxX = Math.Max(monitorLeft + ScreenMargin,
            monitorLeft + monitorWidth - ghostWidth - ScreenMargin);
        var maxY = Math.Max(monitorTop + ScreenMargin,
            monitorTop + monitorHeight - ghostHeight - ScreenMargin);

        return (
            Math.Clamp(x, monitorLeft + ScreenMargin, maxX),
            Math.Clamp(y, monitorTop + ScreenMargin, maxY));
    }
}
