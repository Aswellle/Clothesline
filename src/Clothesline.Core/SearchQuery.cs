using System.Globalization;
using System.Text;

namespace Clothesline.Core;

/// <summary>
/// Local search over card fields. Normalization: Unicode NFC + case folding via
/// ToUpperInvariant on NFC text (no NFKC: compatibility forms must keep their meaning).
/// </summary>
public static class SearchQuery
{
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var formD = input.Trim().Normalize(NormalizationForm.FormC);
        return formD.ToUpperInvariant();
    }

    /// <summary>True when any of the searchable fields contains the query.</summary>
    public static bool Matches(ClipEntry entry, string query)
    {
        var normalizedQuery = Normalize(query);
        if (normalizedQuery.Length == 0)
        {
            return true;
        }

        if (Contains(entry.PreviewText, normalizedQuery) ||
            Contains(entry.DisplayTitle, normalizedQuery) ||
            Contains(entry.SourceName, normalizedQuery))
        {
            return true;
        }

        // OCR text makes image cards searchable by the words inside them
        // (docs/00 §5.2 P2). It is local-only content, searched like any other.
        if (Contains(entry.OcrText, normalizedQuery))
        {
            return true;
        }

        if (entry.FileListJson is not null && Contains(entry.FileListJson, normalizedQuery))
        {
            return true;
        }

        return false;
    }

    private static bool Contains(string? haystack, string normalizedNeedle) =>
        !string.IsNullOrEmpty(haystack) && Normalize(haystack).Contains(normalizedNeedle, StringComparison.Ordinal);

    /// <summary>Default ordering: pinned first, then most recent LastCopiedAtUtcMs.</summary>
    public static IEnumerable<ClipEntry> OrderDefault(IEnumerable<ClipEntry> entries) =>
        entries
            .OrderByDescending(e => e.Pinned)
            .ThenByDescending(e => e.LastCopiedAtUtcMs);

    /// <summary>
    /// Combined query + kind + time-range filter over default ordering
    /// (docs/00 §5.2 P1: 内容类型/时间筛选). Null kind or since = no filter.
    /// </summary>
    public static IEnumerable<ClipEntry> Filter(
        IEnumerable<ClipEntry> entries,
        string query,
        ClipKind? kind = null,
        long? sinceUtcMs = null)
    {
        foreach (var entry in OrderDefault(entries))
        {
            if (kind.HasValue && entry.Kind != kind.Value)
            {
                continue;
            }

            if (sinceUtcMs.HasValue && entry.LastCopiedAtUtcMs < sinceUtcMs.Value)
            {
                continue;
            }

            if (Matches(entry, query))
            {
                yield return entry;
            }
        }
    }

    public static string FormatTimestamp(long utcMs) =>
        DateTimeOffset.FromUnixTimeMilliseconds(utcMs).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);
}
