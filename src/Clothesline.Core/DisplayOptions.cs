namespace Clothesline.Core;

/// <summary>How content that the user chose to hide is presented.</summary>
public enum RedactionStyle
{
    /// <summary>Decorative blurred bars; the original text is never rendered.</summary>
    Blur,

    /// <summary>No content area at all; the card keeps only essential metadata.</summary>
    Remove,
}

/// <summary>
/// User-controlled visibility of card content (privacy settings). Copy and
/// drag always use the stored payload; only what is rendered is reduced.
/// The contract is deliberate: card type, time, pin/availability, file count
/// and the rich-text marker are structural and always visible; everything that
/// can identify content — text, link host, file names, media pixels, source app
/// — is controlled here.
/// </summary>
public sealed record DisplayOptions
{
    public bool ShowSourceName { get; init; } = true;
    public bool ShowPreviewText { get; init; } = true;
    public bool ShowImageThumbnails { get; init; } = true;
    public bool MaskUrlQuery { get; init; } = false;
    public bool HideFilePaths { get; init; } = false;

    /// <summary>Presentation of hidden text previews.</summary>
    public RedactionStyle HiddenContentStyle { get; init; } = RedactionStyle.Blur;

    public static DisplayOptions Default { get; } = new();

    /// <summary>Hides everything except the card type, time and state.</summary>
    public static DisplayOptions Discreet { get; } = new()
    {
        ShowSourceName = false,
        ShowPreviewText = false,
        ShowImageThumbnails = false,
        MaskUrlQuery = true,
        HideFilePaths = true,
        HiddenContentStyle = RedactionStyle.Remove,
    };

    /// <summary>Strips the query/fragment from a URL for display.</summary>
    public static string MaskUrl(string url)
    {
        var query = url.IndexOfAny(new[] { '?', '#' });
        return query < 0 ? url : url[..query];
    }
}
