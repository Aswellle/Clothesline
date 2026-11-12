using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class FineScrollMathTests
{
    [Fact]
    public void One_notch_moves_a_small_step_in_the_gesture_direction()
    {
        Assert.Equal(FineScrollMath.WheelStep, FineScrollMath.FromWheel(0, -120, 1000));
        Assert.Equal(0, FineScrollMath.FromWheel(FineScrollMath.WheelStep, 120, 1000));
    }

    [Fact]
    public void Partial_deltas_from_a_touchpad_move_a_partial_step()
    {
        Assert.Equal(115, FineScrollMath.FromWheel(100, -60, 1000));
        Assert.Equal(92.5, FineScrollMath.FromWheel(100, 30, 1000));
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
