namespace Clothesline.Core;

/// <summary>
/// Wheel scrolling for long forms. One notch moves 150 DIP (about three and
/// a half settings rows) so a full settings pass takes a handful of notches,
/// and successive notches stack onto a moving target: the window animates
/// toward <see cref="NextTarget"/> with a short exponential approach, which
/// reads as light and responsive instead of one heavy eased jump per notch.
/// </summary>
public static class FineScrollMath
{
    /// <summary>Offset change for one wheel notch.</summary>
    public const double WheelStep = 150;

    /// <summary>Target offset after a wheel tick, relative to the current
    /// animation target (not the mid-animation offset) so fast successive
    /// notches accumulate instead of resetting each other.</summary>
    public static double NextTarget(double currentTarget, int delta, double maxOffset) =>
        Math.Clamp(currentTarget - (delta / 120.0) * WheelStep, 0, Math.Max(0, maxOffset));

    public static double FromWheel(double offset, int delta, double maxOffset) =>
        NextTarget(offset, delta, maxOffset);
}
