using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class FineScrollMathTests
{
    [Fact]
    public void One_notch_moves_a_full_settings_row_group_in_the_gesture_direction()
    {
        Assert.Equal(FineScrollMath.WheelStep, FineScrollMath.FromWheel(0, -120, 1000));
        Assert.Equal(0, FineScrollMath.FromWheel(FineScrollMath.WheelStep, 120, 1000));
        Assert.Equal(150, FineScrollMath.WheelStep);
    }

    [Fact]
    public void Partial_deltas_from_a_touchpad_move_a_partial_step()
    {
        Assert.Equal(175, FineScrollMath.FromWheel(100, -60, 1000));
        Assert.Equal(62.5, FineScrollMath.FromWheel(100, 30, 1000));
    }

    [Fact]
    public void Successive_notches_stack_onto_the_moving_target()
    {
        // Two fast notches in the same burst accumulate relative to the
        // animation target, not the mid-animation offset, so a burst of
        // three covers 450 DIP instead of stalling at one notch.
        var t1 = FineScrollMath.NextTarget(0, -120, 1500);
        var t2 = FineScrollMath.NextTarget(t1, -120, 1500);
        var t3 = FineScrollMath.NextTarget(t2, -120, 1500);
        Assert.Equal(150, t1);
        Assert.Equal(300, t2);
        Assert.Equal(450, t3);

        // And the clamps still apply to the accumulated target.
        Assert.Equal(1500, FineScrollMath.NextTarget(1400, -120, 1500));
        Assert.Equal(0, FineScrollMath.NextTarget(100, 120, 1500));
    }

    [Fact]
    public void Targets_are_clamped_to_the_scrollable_range()
    {
        Assert.Equal(0, FineScrollMath.FromWheel(10, 120, 1000));
        Assert.Equal(1000, FineScrollMath.FromWheel(990, -120, 1000));
        Assert.Equal(0, FineScrollMath.FromWheel(50, -120, -10));
        Assert.Equal(1000, FineScrollMath.FromWheel(0, -4000, 1000));
    }
}
