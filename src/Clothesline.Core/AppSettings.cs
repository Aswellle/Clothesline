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
    public string Theme { get; init; } = "system"; // system | light | dark

    public int MaxEntries { get; init; } = ClipboardFormats.DefaultMaxEntries;
    public long TotalBudgetBytes { get; init; } = ClipboardFormats.DefaultTotalBudgetBytes;
    public int MaxPinned { get; init; } = ClipboardFormats.DefaultMaxPinned;

    public string[] ExcludedProcesses { get; init; } = Array.Empty<string>();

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
