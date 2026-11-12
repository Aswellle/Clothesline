using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class ShelfScrollMathTests
{
    [Fact]
    public void CardStep_uses_the_realized_slot_width_and_gutters()
    {
        Assert.Equal(268, ShelfScrollMath.CardStep(250, 9, 9));
    }

    [Theory]
    [InlineData(0, 9, 9)]
    [InlineData(double.NaN, 0, 0)]
    [InlineData(-5, 9, 9)]
    public void CardStep_falls_back_before_layout(double width, double left, double right)
    {
        Assert.Equal(ShelfScrollMath.FallbackCardStep, ShelfScrollMath.CardStep(width, left, right));
    }

    [Fact]
    public void Step_moves_one_slot_and_clamps_at_both_ends()
    {
        Assert.Equal(268, ShelfScrollMath.Step(0, 268, 1000, +1));
        Assert.Equal(0, ShelfScrollMath.Step(100, 268, 1000, -1));
        Assert.Equal(1000, ShelfScrollMath.Step(900, 268, 1000, +1));
    }

    [Fact]
    public void FromWheel_moves_backwards_for_a_downward_wheel()
    {
        Assert.Equal(192, ShelfScrollMath.FromWheel(0, -120, 1000));
        Assert.Equal(0, ShelfScrollMath.FromWheel(100, 120, 1000));
        Assert.Equal(1000, ShelfScrollMath.FromWheel(990, -120, 1000));
    }

    [Fact]
    public void FromHorizontalWheel_follows_the_gesture_direction()
    {
        Assert.Equal(99.6, ShelfScrollMath.FromHorizontalWheel(80, 14, 1000), 3);
        Assert.Equal(0, ShelfScrollMath.FromHorizontalWheel(50, -120, 1000));
    }

    [Fact]
    public void Clamp_never_returns_a_negative_offset()
    {
        Assert.Equal(0, ShelfScrollMath.Clamp(-50, 1000));
        Assert.Equal(0, ShelfScrollMath.Clamp(50, -10));
    }
}
