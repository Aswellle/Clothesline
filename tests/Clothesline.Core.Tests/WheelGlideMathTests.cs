using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

/// <summary>
/// The inertial glide model: a notch adds velocity, friction bleeds it off,
/// and the swept distance of one notch lands near the tuned target. Burst
/// behaviour (fast successive notches) is verified by integration — that is
/// exactly what the "swept distance matches the wheel speed" requirement is.
/// </summary>
public class WheelGlideMathTests
{
    private const double Dt = 1.0 / 120.0; // fine integration step

    /// <summary>Integrates the glide for one notch until it stops.</summary>
    private static double IntegrateTravel(double velocity, double maxOffset = 2000, double startOffset = 0)
    {
        var offset = startOffset;
        var guard = 0;
        while (Math.Abs(velocity) > 0.001 && guard++ < 10_000)
        {
            (offset, velocity) = WheelGlideMath.Advance(offset, velocity, Dt, maxOffset);
        }

        return offset;
    }

    [Fact]
    public void One_notch_travels_about_the_tuned_distance()
    {
        var travel = IntegrateTravel(WheelGlideMath.Pulse(-120));
        var expected = WheelGlideMath.VelocityGainPerNotch / WheelGlideMath.FrictionPerSecond;
        Assert.InRange(travel, expected * 0.98, expected * 1.02); // ≈150 DIP
        Assert.InRange(travel, 140, 160);
    }

    [Fact]
    public void Opposite_notch_travels_up_from_mid_panel()
    {
        // Scrolling up only happens mid-panel (the top edge clamps to zero).
        var end = IntegrateTravel(WheelGlideMath.Pulse(120), startOffset: 500);
        Assert.InRange(500 - end, 140, 160);
    }

    [Fact]
    public void Velocity_bleeds_off_exponentially()
    {
        // After one friction time constant the velocity is e^-1 of the start.
        var (_, v) = WheelGlideMath.Advance(0, 900, 1.0 / WheelGlideMath.FrictionPerSecond, 2000);
        Assert.Equal(900 * Math.Exp(-1), v, 3);
    }

    [Fact]
    public void A_burst_sweeps_farther_than_one_notch_but_stays_bounded()
    {
        // Five fast notches (130 ms apart) integrate to one continuous glide.
        var offset = 0.0;
        var velocity = 0.0;
        var t = 0.0;
        for (var notch = 0; notch < 5; notch++)
        {
            // simulate 130 ms of gliding, then the notch pulse lands
            while (t < notch * 0.130)
            {
                (offset, velocity) = WheelGlideMath.Advance(offset, velocity, Dt, 2000);
                t += Dt;
            }

            velocity += WheelGlideMath.Pulse(-120);
        }

        while (Math.Abs(velocity) > 0.001)
        {
            (offset, velocity) = WheelGlideMath.Advance(offset, velocity, Dt, 2000);
        }

        // A five-notch burst sweeps several times one notch's travel — it is
        // NOT five equal 150-DIP steps glued together (that would be 750).
        Assert.True(offset > 750, $"burst travel {offset} should exceed 750");
        Assert.True(offset < 2000, $"burst travel {offset} should stay bounded");
    }

    [Fact]
    public void Reaching_an_edge_kills_the_velocity()
    {
        var (offset, velocity) = WheelGlideMath.Advance(50, -6000, 0.5, 1000);
        Assert.Equal(0, offset);
        Assert.Equal(0, velocity);

        var (offset2, velocity2) = WheelGlideMath.Advance(990, 6000, 0.5, 1000);
        Assert.Equal(1000, offset2);
        Assert.Equal(0, velocity2);
    }

    [Fact]
    public void Zero_dt_is_a_no_op()
    {
        var (offset, velocity) = WheelGlideMath.Advance(123.4, 900, 0, 1000);
        Assert.Equal(123.4, offset);
        Assert.Equal(900, velocity);
    }
}
