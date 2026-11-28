using System.Text.Json;

namespace Clothesline.Core;

/// <summary>User preferences (docs/01 §8 defaults). Never contains secrets.</summary>
public sealed record AppSettings
{
    public uint HotkeyModifiers { get; init; } = 0x0003; // MOD_CONTROL | MOD_ALT
    public uint HotkeyVirtualKey { get; init; } = 0x56;  // V

    public bool CaptureText { get; init; } = true;
    public bool CaptureImage { get; init; } = true;
    public bool CaptureFiles { get; init; } = true;
    public bool AutoShowOnCopy { get; init; }
    public bool AutoStart { get; init; }
    public bool AutoPaste { get; init; }

    /// <summary>
    /// Startup catch-up: read the clipboard's current state once on launch so
    /// content copied before launch or while the pipeline was still starting
    /// up is not silently lost. On by default; an already-stored card keeps
    /// its original timestamps when the catch-up re-reads it.
    /// </summary>
    public bool StartupCatchUpEnabled { get; init; } = true;

    /// <summary>Local OCR of image cards for search (docs/00 §5.2 P2). Off by
    /// default; runs on-device only and never sends pixels anywhere.</summary>
    public bool OcrSearchEnabled { get; init; }

    // Privacy display switches (what a card may reveal).
    public bool ShowSourceName { get; init; } = true;
    public bool ShowPreviewText { get; init; } = true;
    public bool ShowImageThumbnails { get; init; } = true;
    public bool MaskUrlQuery { get; init; }
    public bool HideFilePaths { get; init; }

    /// <summary>Presentation of hidden text: "blur" (default) or "remove".</summary>
    public string HiddenContentStyle { get; init; } = "blur";

    /// <summary>Shelf auto-hide delay in seconds; 0 keeps it open until dismissed.</summary>
    public int AutoHideSeconds { get; init; } = 8;
    public string Theme { get; init; } = "system"; // system | light | dark

    /// <summary>Rope/pin colour preset; see RopeThemes (walnut is the default).</summary>
    public string RopeTheme { get; init; } = "walnut";

    /// <summary>
    /// Display device the user last explicitly asked the shelf onto (tray
    /// "显示晾衣绳"). Empty means follow the foreground window. Remembered so
    /// the shelf returns to the chosen display instead of chasing the focus.
    /// </summary>
    public string LastManualMonitor { get; init; } = string.Empty;

    public int MaxEntries { get; init; } = ClipboardFormats.DefaultMaxEntries;
    public long TotalBudgetBytes { get; init; } = ClipboardFormats.DefaultTotalBudgetBytes;
    public int MaxPinned { get; init; } = ClipboardFormats.DefaultMaxPinned;

    public string[] ExcludedProcesses { get; init; } = Array.Empty<string>();

    /// <summary>
    /// True when the source is excluded. Entries and names are normalized:
    /// trimmed, ".exe" suffix stripped, case-insensitive — so an entry
    /// "notepad.exe" matches a process reported as "notepad" and vice versa.
    /// </summary>
    public bool IsProcessExcluded(string? processName, string? executableName)
    {
        if (ExcludedProcesses.Length == 0)
        {
            return false;
        }

        var normalizedProcess = NormalizeProcessName(processName);
        var normalizedExecutable = NormalizeProcessName(executableName);

        foreach (var raw in ExcludedProcesses)
        {
            var entry = NormalizeProcessName(raw);
            if (entry.Length == 0)
            {
                continue;
            }

            if ((normalizedProcess.Length > 0 && normalizedProcess == entry) ||
                (normalizedExecutable.Length > 0 && normalizedExecutable == entry))
            {
                return true;
            }
        }

        return false;
    }

    private static string NormalizeProcessName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        var trimmed = name.Trim();
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^4];
        }

        return trimmed.ToUpperInvariant();
    }

    public string ToJson() => JsonSerializer.Serialize(this);

    public static AppSettings FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new AppSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    public DisplayOptions ToDisplayOptions() => new()
    {
        ShowSourceName = ShowSourceName,
        ShowPreviewText = ShowPreviewText,
        ShowImageThumbnails = ShowImageThumbnails,
        MaskUrlQuery = MaskUrlQuery,
        HideFilePaths = HideFilePaths,
        HiddenContentStyle = ParseHiddenContentStyle(HiddenContentStyle),
    };

    private static RedactionStyle ParseHiddenContentStyle(string? value) =>
        string.Equals(value, "remove", StringComparison.OrdinalIgnoreCase)
            ? RedactionStyle.Remove
            : RedactionStyle.Blur;

    public RetentionOptions ToRetentionOptions()
    {
        // Values at or below zero can only come from a corrupted settings row
        // (the settings UI never produces them); fall back to the shipped
        // defaults instead of letting one bad row evict the whole history.
        var maxEntries = MaxEntries > 0 ? MaxEntries : ClipboardFormats.DefaultMaxEntries;
        var budget = TotalBudgetBytes > 0 ? TotalBudgetBytes : ClipboardFormats.DefaultTotalBudgetBytes;
        var maxPinned = MaxPinned > 0 ? MaxPinned : ClipboardFormats.DefaultMaxPinned;
        return new RetentionOptions
        {
            MaxEntries = maxEntries,
            TotalPayloadBudgetBytes = budget,
            MaxPinned = maxPinned,
        };
    }
}
