namespace Clothesline.Core;

/// <summary>
/// Pure math for the shelf's horizontal panning: card-slot width, clamped
/// targets and the wheel-to-offset conversion. Kept out of the window so the
/// stepping behaviour is unit-testable.
/// </summary>
public static class ShelfScrollMath
{
    /// <summary>Used until a card container has been realized (250 width + 2×9 margins).</summary>
    public const double FallbackCardStep = 268;

    /// <summary>Offset change for one wheel notch (vertical wheel pans horizontally).</summary>
    public const double WheelNotchStep = 192;

    /// <summary>Card slot width from its realized container, including gutters.</summary>
    public static double CardStep(double containerWidth, double marginLeft, double marginRight)
    {
        if (double.IsNaN(containerWidth) || containerWidth <= 0)
        {
            return FallbackCardStep;
        }

        return containerWidth + Math.Max(0, marginLeft) + Math.Max(0, marginRight);
    }

    public static double Clamp(double offset, double maxOffset) =>
        Math.Clamp(offset, 0, Math.Max(0, maxOffset));

    /// <summary>Target offset for one chevron step; direction -1 = toward newer.</summary>
    public static double Step(double offset, double step, double maxOffset, int direction) =>
        Clamp(offset + (direction < 0 ? -step : step), maxOffset);

    /// <summary>Target offset for a vertical wheel delta (positive = down = older).</summary>
    public static double FromWheel(double offset, int delta, double maxOffset) =>
        Clamp(offset - (delta / 120.0) * WheelNotchStep, maxOffset);

    /// <summary>Target offset for a horizontal touchpad delta (positive = right).</summary>
    public static double FromHorizontalWheel(double offset, int delta, double maxOffset) =>
        Clamp(offset + delta * 1.4, maxOffset);
}
