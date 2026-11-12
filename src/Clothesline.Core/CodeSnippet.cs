using System.Text.RegularExpressions;

namespace Clothesline.Core;

/// <summary>
/// Conservative heuristic for "this text looks like source code"
/// (docs/01 §5 P2: 代码分类). Presentation only — the stored kind stays Text so
/// search, storage and restore contracts are unchanged. Two independent
/// signals are required, so prose, config values and single keywords never
/// get the code treatment.
/// </summary>
public static partial class CodeSnippet
{
    [GeneratedRegex(
        @"\b(using|namespace|class|struct|interface|enum|def|function|func|const|let|var|import|package|public|private|protected|return|switch|foreach|elif)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeywordRegex();

    [GeneratedRegex(
        @"\b(select\s+\*|insert\s+into|update\s+\w+\s+set|delete\s+from|create\s+table|alter\s+table|drop\s+table)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SqlRegex();

    /// <summary>Guessed language label, or null when the text is not code-like.</summary>
    public static string? GuessLanguage(string? text)
    {
        if (!IsCode(text))
        {
            return null;
        }

        var candidate = text!.Trim();

        if (candidate.StartsWith('{') || candidate.StartsWith('['))
        {
            if ((candidate.EndsWith('}') || candidate.EndsWith(']')) && candidate.Contains('"') && candidate.Contains(':'))
            {
                return "JSON";
            }
        }

        if (candidate.StartsWith('<') && candidate.Contains("</"))
        {
            return candidate.Contains("<html", StringComparison.OrdinalIgnoreCase) ||
                   candidate.Contains("<!doctype html", StringComparison.OrdinalIgnoreCase)
                ? "HTML"
                : "XML";
        }

        if (candidate.StartsWith("#!"))
        {
            return "Shell";
        }

        if (SqlRegex().IsMatch(candidate))
        {
            return "SQL";
        }

        if (candidate.Contains("using ", StringComparison.OrdinalIgnoreCase) &&
            candidate.Contains("namespace ", StringComparison.OrdinalIgnoreCase))
        {
            return "C#";
        }

        if (Regex.IsMatch(candidate, @"^\s*(public|internal|private)?\s*(sealed|static|abstract)?\s*class\s+\w+", RegexOptions.Multiline))
        {
            return "C#";
        }

        if (Regex.IsMatch(candidate, @"^\s*def\s+\w+\s*\(", RegexOptions.Multiline))
        {
            return "Python";
        }

        if (candidate.Contains("=>") &&
            (candidate.Contains("function", StringComparison.OrdinalIgnoreCase) ||
             Regex.IsMatch(candidate, @"\b(const|let|var)\s+\w+\s*=")))
        {
            return "JavaScript";
        }

        if (candidate.Contains('{') && candidate.Contains(';') &&
            candidate.Contains(':') &&
            (candidate.Contains("px", StringComparison.OrdinalIgnoreCase) ||
             candidate.Contains("color", StringComparison.OrdinalIgnoreCase) ||
             candidate.Contains("::", StringComparison.Ordinal)))
        {
            return "CSS";
        }

        return null;
    }

    /// <summary>True when the text carries at least two independent code signals.</summary>
    public static bool IsCode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var candidate = text.Trim();
        if (candidate.Length < 12)
        {
            return false;
        }

        // A shebang is unambiguous on its own.
        if (candidate.StartsWith("#!"))
        {
            return true;
        }

        var signals = 0;
        if (candidate.StartsWith('{') || candidate.StartsWith('['))
        {
            // Nothing but structured data begins a text paste with a brace.
            signals++;
        }

        if (candidate.Contains('{') && candidate.Contains('}'))
        {
            signals++;
        }

        if (candidate.Contains(';'))
        {
            signals++;
        }

        if (KeywordRegex().IsMatch(candidate))
        {
            signals++;
        }

        if (candidate.Contains("</"))
        {
            signals++;
        }

        if (candidate.StartsWith('<') && candidate.Contains('>', StringComparison.Ordinal))
        {
            signals++;
        }

        if (candidate.Contains("=>"))
        {
            signals++;
        }

        if (candidate.Contains("//") || candidate.Contains("/*"))
        {
            signals++;
        }

        if (SqlRegex().IsMatch(candidate))
        {
            signals++;
        }

        // Any line with real indentation is structural, never prose.
        if (Regex.IsMatch(candidate, @"(?m)^[ \t]{2,}\S"))
        {
            signals++;
        }

        return signals >= 2;
    }
}
