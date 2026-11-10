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
    public string Theme { get; init; } = "system"; // system | light | dark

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

    public RetentionOptions ToRetentionOptions() => new()
    {
        MaxEntries = MaxEntries,
        TotalPayloadBudgetBytes = TotalBudgetBytes,
        MaxPinned = MaxPinned,
    };
}
