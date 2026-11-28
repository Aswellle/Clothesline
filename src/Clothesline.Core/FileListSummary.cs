using System.Text.Json;

namespace Clothesline.Core;

/// <summary>
/// Distinguishable summary of a files card: count, leading names and how many
/// paths no longer exist. The existence probe is injected so the logic stays
/// testable without touching the file system.
/// </summary>
public sealed record FileListSummary(
    IReadOnlyList<string> Paths,
    int Count,
    int MissingCount,
    string? FirstName,
    string FileSummary,
    string ExistenceLabel)
{
    public bool HasMissing => MissingCount > 0;

    public static FileListSummary Empty { get; } = new(
        Array.Empty<string>(), 0, 0, null, "文件列表不可用", string.Empty);

    /// <summary>Parses the stored JSON and probes at most <paramref name="probeLimit"/> paths.</summary>
    public static FileListSummary FromJson(string? json, Func<string, bool> exists, int probeLimit = 20)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Empty;
        }

        string[]? paths;
        try
        {
            paths = JsonSerializer.Deserialize<string[]>(json);
        }
        catch (JsonException)
        {
            return Empty;
        }

        if (paths is null || paths.Length == 0)
        {
            return Empty;
        }

        var missing = 0;
        foreach (var path in paths.Take(probeLimit))
        {
            try
            {
                if (!exists(path))
                {
                    missing++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                missing++;
            }
        }

        var firstName = paths[0].Split('\\', '/').LastOrDefault(n => n.Length > 0) ?? paths[0];
        var summary = paths.Length == 1 ? firstName : $"{firstName} 等 {paths.Length} 项";
        // The probe window may be smaller than the list: a numeric count then
        // reads as "N of the whole list", which understates (or, when the
        // misses sit outside the window, hides) the real situation. Exact
        // counts are only stated when every path was probed.
        var existence = missing <= 0
            ? string.Empty
            : paths.Length <= probeLimit
                ? (paths.Length == 1 ? "文件已不存在" : $"有 {missing} 项已不存在")
                : "部分文件已不存在";

        return new FileListSummary(
            paths,
            paths.Length,
            missing,
            firstName,
            summary,
            existence);
    }
}
