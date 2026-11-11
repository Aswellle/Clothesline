namespace Clothesline.Core;

/// <summary>
/// Pure zoom math for the image viewer. Scales are 1.0 = one image pixel per
/// device-independent pixel; "fit" never upscales past 100% so small images
/// stay crisp instead of blurring.
/// </summary>
public static class ZoomPolicy
{
    public const double MinScale = 0.05;
    public const double MaxScale = 16.0;

    /// <summary>Scale that fits the image inside the viewport, capped at 1.0.</summary>
    public static double ComputeFitScale(int imageWidth, int imageHeight, double viewportWidth, double viewportHeight)
    {
        if (imageWidth <= 0 || imageHeight <= 0 || viewportWidth <= 0 || viewportHeight <= 0)
        {
            return 1.0;
        }

        var scale = Math.Min(viewportWidth / imageWidth, viewportHeight / imageHeight);
        return Clamp(Math.Min(scale, 1.0));
    }

    public static double Clamp(double scale) =>
        Math.Clamp(double.IsFinite(scale) ? scale : 1.0, MinScale, MaxScale);

    /// <summary>Next zoom step (keyboard / buttons), clamped and rounded to 1%.</summary>
    public static double Step(double current, double factor) =>
        Math.Round(Clamp(Clamp(current) * factor), 2);

    /// <summary>Percentage label such as "84%" (never rounds to 0 for tiny scales).</summary>
    public static string FormatPercent(double scale) =>
        $"{Math.Max(1, Math.Round(Clamp(scale) * 100))}%";
}
