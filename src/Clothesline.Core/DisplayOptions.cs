namespace Clothesline.Core;

/// <summary>
/// User-controlled visibility of card content (privacy settings). Copy and
/// drag always use the stored payload; only what is rendered is reduced.
/// </summary>
public sealed record DisplayOptions
{
    public bool ShowSourceName { get; init; } = true;
    public bool ShowPreviewText { get; init; } = true;
    public bool ShowImageThumbnails { get; init; } = true;
    public bool MaskUrlQuery { get; init; } = false;
    public bool HideFilePaths { get; init; } = false;

    public static DisplayOptions Default { get; } = new();

    /// <summary>Hides everything except the card type and time.</summary>
    public static DisplayOptions Discreet { get; } = new()
    {
        ShowSourceName = false,
        ShowPreviewText = false,
        ShowImageThumbnails = false,
        MaskUrlQuery = true,
        HideFilePaths = true,
    };

    /// <summary>Strips the query/fragment from a URL for display.</summary>
    public static string MaskUrl(string url)
    {
        var query = url.IndexOfAny(new[] { '?', '#' });
        return query < 0 ? url : url[..query];
    }
}
