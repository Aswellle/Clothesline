namespace Clothesline.Core;

/// <summary>
/// Preset colour themes for the rope and pins. All presets are low-saturation
/// so they never compete with desktop content; each has light and dark parts.
/// </summary>
public static class RopeThemes
{
    public record Palette(string Rope, string Pin);

    /// <summary>Key → (light palette, dark palette).</summary>
    private static readonly Dictionary<string, (Palette Light, Palette Dark)> Presets = new(StringComparer.OrdinalIgnoreCase)
    {
        // Classic walnut: the default from the original design.
        ["walnut"] = (new Palette("#7C6248", "#C08A57"), new Palette("#9A7A58", "#A9744A")),
        // 靛蓝: calm, blends with most IDE/browser chrome.
        ["indigo"] = (new Palette("#4A5E7C", "#6C84A8"), new Palette("#7A8CA8", "#8FA3C4")),
        // 松绿: soft green, low contrast against wallpapers.
        ["pine"] = (new Palette("#4E6B52", "#6E9274"), new Palette("#7C9A82", "#94B098")),
        // 酒红: warm accent without glare.
        ["wine"] = (new Palette("#7C4A52", "#A86C74"), new Palette("#A87C84", "#C09498")),
        // 藕紫: muted violet.
        ["plum"] = (new Palette("#6B5470", "#9078A0"), new Palette("#9C88A8", "#B4A2C0")),
        // 石墨: near-neutral for strict work environments.
        ["graphite"] = (new Palette("#555B63", "#7E8790"), new Palette("#8A9199", "#A6ADB5")),
    };

    /// <summary>Ordered preset keys for the settings combo (default first);
    /// an explicit array so display order is a contract, not dictionary luck.</summary>
    public static IReadOnlyList<string> Keys { get; } =
        new[] { "walnut", "indigo", "pine", "wine", "plum", "graphite" };

    /// <summary>Resolves the palette; unknown keys fall back to the walnut default.</summary>
    public static Palette Resolve(string? theme, bool dark)
    {
        if (theme is not null && Presets.TryGetValue(theme, out var preset))
        {
            return dark ? preset.Dark : preset.Light;
        }

        var fallback = Presets["walnut"];
        return dark ? fallback.Dark : fallback.Light;
    }
}
