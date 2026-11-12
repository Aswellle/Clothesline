namespace Clothesline.Core;

/// <summary>
/// Fine-grained wheel scrolling for long forms. One notch moves less than the
/// platform default (three text lines, roughly 48 DIP) so a single settings row
/// can be brought into view without overshooting and scrolling back.
/// </summary>
public static class FineScrollMath
{
    /// <summary>Offset change for one wheel notch.</summary>
    public const double WheelStep = 30;

    public static double FromWheel(double offset, int delta, double maxOffset) =>
        Math.Clamp(offset - (delta / 120.0) * WheelStep, 0, Math.Max(0, maxOffset));
}
