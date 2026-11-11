namespace Clothesline.Core;

/// <summary>
/// Pure math for the shelf scroll affordances: whether edge chevrons should
/// show because older/newer cards sit beyond the visible strip. Used by the
/// shelf window so the decision is unit-testable.
/// </summary>
public static class ScrollHints
{
    /// <summary>Tolerates sub-pixel layout rounding so hints never flicker.</summary>
    private const double Epsilon = 0.5;

    /// <summary>True when content sits to the left of the viewport.</summary>
    public static bool CanScrollLeft(double offset) => offset > Epsilon;

    /// <summary>True when content sits beyond the right edge of the viewport.</summary>
    public static bool CanScrollRight(double offset, double viewport, double extent) =>
        offset + viewport < extent - Epsilon;
}
