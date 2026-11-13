using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class DragGhostPlacementTests
{
    [Fact]
    public void Places_below_right_of_the_cursor_by_default()
    {
        var (x, y) = DragGhostPlacement.Position(100, 100, 220, 120, 0, 0, 1920, 1080);

        Assert.Equal(100 + DragGhostPlacement.CursorOffsetX, x);
        Assert.Equal(100 + DragGhostPlacement.CursorOffsetY, y);
    }

    [Fact]
    public void Flips_left_when_the_ghost_would_cross_the_right_edge()
    {
        // Cursor 80 px from the right edge with a 220 px ghost: below-right
        // would overflow, so the ghost moves to the cursor's left side.
        var cursorX = 1920 - 80;
        var (x, _) = DragGhostPlacement.Position(cursorX, 100, 220, 120, 0, 0, 1920, 1080);

        Assert.Equal(cursorX - DragGhostPlacement.CursorOffsetX - 220, x);
    }

    [Fact]
    public void Flips_up_when_the_ghost_would_cross_the_bottom_edge()
    {
        var cursorY = 1080 - 60;
        var (_, y) = DragGhostPlacement.Position(100, cursorY, 220, 120, 0, 0, 1920, 1080);

        Assert.Equal(cursorY - DragGhostPlacement.CursorOffsetY - 120, y);
    }

    [Fact]
    public void Flips_both_sides_in_the_bottom_right_corner()
    {
        var cursorX = 1900;
        var cursorY = 1070;
        var (x, y) = DragGhostPlacement.Position(cursorX, cursorY, 220, 120, 0, 0, 1920, 1080);

        Assert.Equal(cursorX - DragGhostPlacement.CursorOffsetX - 220, x);
        Assert.Equal(cursorY - DragGhostPlacement.CursorOffsetY - 120, y);
    }

    [Fact]
    public void Flipping_stays_inside_the_left_edge_of_the_monitor()
    {
        // A very wide ghost flipped from a cursor near the left edge would
        // still overflow left; the clamp must keep it on the monitor.
        var (x, _) = DragGhostPlacement.Position(30, 100, 2200, 120, 0, 0, 1920, 1080);

        Assert.Equal(4, x); // ScreenMargin
    }

    [Fact]
    public void Clamps_when_the_ghost_is_bigger_than_the_monitor()
    {
        // A huge ghost must not produce an inverted clamp range or leave the
        // monitor entirely.
        var (x, y) = DragGhostPlacement.Position(100, 100, 4000, 3000, 0, 0, 1920, 1080);

        Assert.Equal(4, x);
        Assert.Equal(4, y);
    }

    [Fact]
    public void Placement_respects_a_secondary_monitor_origin()
    {
        // Monitor at (1920,0): placement math is relative to that rect, not
        // the virtual desktop, so offsets never bridge across screens.
        var (x, y) = DragGhostPlacement.Position(2000, 100, 220, 120, 1920, 0, 1920, 1080);

        Assert.Equal(2018, x);
        Assert.Equal(120, y);
    }

    [Fact]
    public void Interior_cursor_far_from_edges_never_flips()
    {
        var (x, y) = DragGhostPlacement.Position(500, 400, 220, 120, 0, 0, 1920, 1080);

        Assert.Equal(518, x);
        Assert.Equal(420, y);
    }
}
