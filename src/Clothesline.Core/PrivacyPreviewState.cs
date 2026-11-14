using System.Text.Json;

namespace Clothesline.Core;

/// <summary>
/// What the settings panel's privacy preview shows for one combination of the
/// privacy-display switches. The preview is an aggregate sample card that
/// deliberately includes every hideable field (source, preview text, URL with
/// query, file names and a thumbnail) so one glance shows the before/after of
/// each switch. Pure mapping: the panel renders whatever this says, using the
/// same presentation rules the real cards use (decorative bars for blur, a
/// placeholder for remove, query stripping for links, "N 个文件" for paths).
/// </summary>
public sealed record PrivacyPreviewState
{
    public const string SampleSource = "Chrome";
    public const string SamplePreviewText = "季度报表 Q3 的销售明细已同步到共享盘，请查收。";
    public const string SampleUrl = "https://example.com/report?q=secret&lang=zh";
    public const string SampleUrlMasked = "https://example.com/report";
    public const string SampleFirstFile = "Q3销售明细.xlsx";
    public const int SampleFileCount = 2;

    public bool ShowSource { get; init; }

    public enum PreviewPresentation { Visible, Blurred, Removed }

    public PreviewPresentation Preview { get; init; }

    /// <summary>The link line as the shelf would render it (query stripped when masked).</summary>
    public string UrlDisplay { get; init; } = SampleUrl;

    public bool ShowFilePaths { get; init; }

    /// <summary>The files line: "first 等 N 项" normally, "N 个文件" when hidden.</summary>
    public string FilesLine { get; init; } = $"{SampleFirstFile} 等 {SampleFileCount} 项";

    public bool ShowThumbnail { get; init; }

    public static PrivacyPreviewState From(DisplayOptions options)
    {
        var url = options.MaskUrlQuery ? DisplayOptions.MaskUrl(SampleUrl) : SampleUrl;
        return new PrivacyPreviewState
        {
            ShowSource = options.ShowSourceName,
            Preview = !options.ShowPreviewText
                ? (options.HiddenContentStyle == RedactionStyle.Remove
                    ? PreviewPresentation.Removed
                    : PreviewPresentation.Blurred)
                : PreviewPresentation.Visible,
            UrlDisplay = url,
            ShowFilePaths = !options.HideFilePaths,
            FilesLine = options.HideFilePaths
                ? $"{SampleFileCount} 个文件"
                : $"{SampleFirstFile} 等 {SampleFileCount} 项",
            ShowThumbnail = options.ShowImageThumbnails,
        };
    }
}
