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

    /// <summary>
    /// Application-level palette for the secondary windows (search, settings,
    /// full text): same keys the windows used to define locally, which shadowed
    /// any theme resource and kept them permanently light. Dark values follow
    /// the chrome palette; they need a visual pass on a real dark-mode run.
    /// </summary>
    public static IReadOnlyList<(string Key, string Light, string Dark)> ApplicationPalette { get; } = new[]
    {
        ("TextBrush", "#181A1F", "#F1F2F5"),
        ("SubtleTextBrush", "#5C616B", "#A9ADB6"),
        ("AccentBrush", "#2F6299", "#8FB6E4"),
        ("BorderBrush", "#DCDEE5", "#3C3E46"),
        ("AccentSoftBrush", "#E7EFF8", "#22303F"),
        ("WarnBrush", "#8A5300", "#E4B768"),
        ("WarnSoftBrush", "#FDF1DC", "#3A2C14"),
        ("PanelBrush", "#FBFBFD", "#202124"),
        ("SurfaceBrush", "#FFFFFF", "#2A2B30"),
        ("OnAccentBrush", "#FFFFFF", "#10151C"),
        ("PreviewSampleBrush", "#4A90D9", "#3F7EC0"),
        ("PreviewHiddenBrush", "#C9D2DC", "#3C3E46"),
        ("PreviewHiddenTextBrush", "#5A6B7E", "#A9ADB6"),
    };

    /// <summary>Writes the application-level brushes for <paramref name="theme"/> ("light"/"dark").</summary>
    public static void ApplyToApplication(string theme)
    {
        var app = System.Windows.Application.Current;
        if (app is null)
        {
            return;
        }

        var dark = theme == "dark";
        foreach (var (key, light, darkColor) in ApplicationPalette)
        {
            app.Resources[key] = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(dark ? darkColor : light));
        }
    }
}
