namespace Clothesline.Core;

/// <summary>
/// Inertial wheel scrolling for the settings panel: a wheel notch adds
/// velocity, the viewport glides by that velocity and bleeds it off with
/// exponential friction — the same model phones and modern desktops use.
/// Successive notches accumulate speed, so the distance swept in a burst
/// matches how fast the user spun the wheel: one continuous glide, never a
/// chain of equal-sized steps stitched together.
/// </summary>
public static class WheelGlideMath
{
    /// <summary>Velocity bleed-off per second (higher = more "attached" feel).
    /// One notch's total travel is VelocityGainPerNotch / FrictionPerSecond.</summary>
    public const double FrictionPerSecond = 6.0;

    /// <summary>Velocity added for one full wheel notch (delta = ±120), in DIP/s.
    /// Tuned so a single notch travels WheelStepTarget (≈150 DIP) and a quick
    /// five-notch burst sweeps most of the panel in one glide.</summary>
    public const double VelocityGainPerNotch = 900;

    /// <summary>Glide stops below this velocity (DIP/s) to land cleanly.</summary>
    public const double StopVelocity = 25;

    /// <summary>Velocity change for a wheel tick; opposite sign of the delta.</summary>
    public static double Pulse(int delta) => -(delta / 120.0) * VelocityGainPerNotch;

    /// <summary>One frame of the glide: move by velocity*dt, bleed velocity by
    /// exponential friction (frame-rate independent), clamp to the scrollable
    /// range — hitting an edge kills the velocity so the panel lands and stays.
    /// </summary>
    public static (double Offset, double Velocity) Advance(
        double offset, double velocity, double dtSeconds, double maxOffset)
    {
        if (dtSeconds <= 0)
        {
            return (offset, velocity);
        }

        var next = offset + velocity * dtSeconds;
        var v = velocity * Math.Exp(-FrictionPerSecond * dtSeconds);

        if (next < 0)
        {
            return (0, 0);
        }

        if (next > Math.Max(0, maxOffset))
        {
            return (Math.Max(0, maxOffset), 0);
        }

        if (Math.Abs(v) < StopVelocity)
        {
            v = 0;
        }

        return (next, v);
    }
}
