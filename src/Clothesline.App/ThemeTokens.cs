using System.Collections.Generic;

namespace Clothesline.App;

/// <summary>
/// Role-brush palette shared by every themed chrome window (shelf, drag
/// ghost). Extracted from ClotheslineWindow.ApplyTheme so a second themed
/// window cannot drift from the card visuals it floats above. Rope colours
/// stay shelf-local; a ghost carries no rope.
/// </summary>
public static class ThemeTokens
{
    /// <summary>(resource key, light colour, dark colour) triples.</summary>
    public static IReadOnlyList<(string Key, string Light, string Dark)> Palette { get; } = new[]
    {
        ("SurfaceBrush", "#F7F8FA", "#2A2B30"),
        ("SurfaceBorderBrush", "#DCDEE5", "#3C3E46"),
        ("TextBrush", "#181A1F", "#F1F2F5"),
        ("SubtleTextBrush", "#5C616B", "#A9ADB6"),
        ("AccentBrush", "#2F6299", "#8FB6E4"),
        ("AccentSoftBrush", "#E7EFF8", "#22303F"),
        ("WarnBrush", "#8A5300", "#E4B768"),
        ("WarnSoftBrush", "#FDF1DC", "#3A2C14"),
        ("ImageOutlineBrush", "#1A000000", "#1AFFFFFF"),
    };
}
