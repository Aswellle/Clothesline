namespace Clothesline.Core;

/// <summary>Well-known clipboard format identifiers for the MVP whitelist.</summary>
public static class ClipboardFormats
{
    // Standard format ids (winuser.h).
    public const int CfUnicodeText = 13;
    public const int CfDib = 8;
    public const int CfDibV5 = 17;
    public const int CfHDrop = 15;

    public const string HtmlFormatName = "HTML Format";
    public const string RichTextFormatName = "Rich Text Format";
    public const string PngFormatName = "PNG";
    public const string UrlFormatName = "UniformResourceLocatorW";

    /// <summary>Internal marker written on every write-back; listener ignores own generations.</summary>
    public const string InternalMarker = "Clothesline.Internal.v1";

    /// <summary>Whitelisted format names (registered formats) in canonical casing.</summary>
    public static readonly IReadOnlyList<string> WhitelistNames = new[]
    {
        HtmlFormatName,
        RichTextFormatName,
        PngFormatName,
        UrlFormatName,
    };

    public static bool IsWhitelistedStandardId(int formatId) =>
        formatId is CfUnicodeText or CfDib or CfDibV5 or CfHDrop;

    /// <summary>Format limits in bytes (docs/04 §6).</summary>
    public const long MaxTextBytes = 1 * 1024 * 1024;
    public const long MaxHtmlBytes = 2 * 1024 * 1024;
    public const long MaxRtfBytes = 4 * 1024 * 1024;
    public const long MaxImageBytes = 32 * 1024 * 1024;
    public const long MaxTotalPayloadBytes = 32 * 1024 * 1024;
    public const int MaxFilePaths = 100;
    public const int MaxFilePathChars = 4096;

    /// <summary>Per-entry limits for history and budgets (docs/01 §8 defaults).</summary>
    public const int DefaultMaxEntries = 300;
    public const long DefaultTotalBudgetBytes = 256L * 1024 * 1024;
    public const int DefaultMaxPinned = 100;

    /// <summary>Returns the size limit for a whitelisted format, or null when unknown.</summary>
    public static long? LimitFor(int formatId, string formatName) => formatId switch
    {
        CfUnicodeText => MaxTextBytes,
        CfHDrop => MaxTotalPayloadBytes,
        CfDib => MaxImageBytes,
        CfDibV5 => MaxImageBytes,
        _ => formatName switch
        {
            HtmlFormatName => MaxHtmlBytes,
            RichTextFormatName => MaxRtfBytes,
            PngFormatName => MaxImageBytes,
            UrlFormatName => MaxTextBytes,
            _ => null,
        },
    };
}
