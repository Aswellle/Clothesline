using System.Globalization;

namespace Clothesline.Core;

/// <summary>Result of classifying a captured generation into a card kind.</summary>
public static class ClipClassifier
{
    /// <summary>
    /// Classifies Unicode text content. Files &gt; Image &gt; Link &gt; Color &gt; Text
    /// priority is applied by the caller when combining formats; this method decides
    /// between Link, Color and Text for text payloads.
    /// </summary>
    public static ClipKind ClassifyText(string text)
    {
        if (IsStandaloneUrl(text))
        {
            return ClipKind.Link;
        }

        return ColorToken.TryParse(text, out _) ? ClipKind.Color : ClipKind.Text;
    }

    /// <summary>
    /// True when the whole text (trimmed) is a standalone http/https URL.
    /// Rejects embedded credentials, whitespace, control chars and other schemes.
    /// </summary>
    public static bool IsStandaloneUrl(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var candidate = text.Trim();
        if (candidate.Contains('\n') || candidate.Contains('\r') || candidate.Contains('\t'))
        {
            return false;
        }

        // Reject control characters anywhere.
        foreach (var c in candidate)
        {
            if (char.IsControl(c))
            {
                return false;
            }
        }

        if (!candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Reject user credentials embedded in the authority (user:pass@host).
        var authorityStart = candidate.IndexOf("://", StringComparison.OrdinalIgnoreCase) + 3;
        var pathStart = candidate.IndexOf('/', authorityStart);
        var authority = pathStart < 0 ? candidate[authorityStart..] : candidate[authorityStart..pathStart];
        if (authority.Contains('@'))
        {
            return false;
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !string.IsNullOrEmpty(uri.Host);
    }

    /// <summary>Builds the card preview: whitespace-only is rejected upstream, lines preserved.
    /// Truncation never splits a surrogate pair — a lone high surrogate at the end would
    /// become ill-formed UTF-16 and turn into U+FFFD after the SQLite round trip.</summary>
    public static string BuildTextPreview(string text, int maxChars = 2000)
    {
        var normalized = text.Replace("\r\n", "\n").TrimEnd();
        if (normalized.Length <= maxChars)
        {
            return normalized;
        }

        var cut = maxChars;
        if (cut > 0 &&
            char.IsHighSurrogate(normalized[cut - 1]) &&
            cut < normalized.Length &&
            char.IsLowSurrogate(normalized[cut]))
        {
            cut--;
        }

        return normalized[..cut];
    }

    /// <summary>Builds the display title for a link card (host).</summary>
    public static string BuildLinkTitle(Uri uri) => uri.Host.ToLowerInvariant();

    /// <summary>Builds the display title for a files card (count + first file).</summary>
    public static string BuildFilesTitle(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return "0 files";
        }

        return paths.Count == 1
            ? Path.GetFileName(paths[0])
            : string.Create(CultureInfo.InvariantCulture, $"{paths.Count} files");
    }

    /// <summary>True when text contains only whitespace — such generations are not captured.</summary>
    public static bool IsWhitespaceOnly(string text) => string.IsNullOrWhiteSpace(text);
}
