using System.IO;
using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>
/// Shared, privacy-filtered projection of one clip. Both the shelf card and the
/// search row consume this so every masking rule lives in exactly one place.
/// The file-existence probe and thumbnail path are injected by the caller.
/// </summary>
public sealed record ClipProjection
{
    public required Guid Id { get; init; }
    public required ClipKind Kind { get; init; }
    public required string DisplayTitle { get; init; }
    public required string SourceName { get; init; }
    public required bool ShowSource { get; init; }
    public required string TimeText { get; init; }
    public required string PreviewText { get; init; }
    public required bool ShowPreviewContent { get; init; }
    public required bool PreviewBlurred { get; init; }
    public required bool PreviewRemoved { get; init; }
    public required bool ShowLinkTitle { get; init; }
    public required bool HasRedactedContent { get; init; }
    public required string? ThumbnailPath { get; init; }
    public required bool IsAvailable { get; init; }
    public required bool IsPinned { get; init; }
    public required bool HasRichText { get; init; }
    public required bool ShowRichText { get; init; }
    public required string FileSummaryText { get; init; }
    public required string FilePathPreview { get; init; }
    public required bool ShowFilePathPreview { get; init; }
    public required bool FileNamesHidden { get; init; }
    public required int FileCount { get; init; }
    public required bool HasMultipleFiles { get; init; }
    public required FileKindInfo.Badge FilePrimaryBadge { get; init; }
    public required string MissingFilesLabel { get; init; }
    public required bool HasMissingFiles { get; init; }
    public required IReadOnlyList<FileKindInfo.Badge> FileBadges { get; init; }
    public required bool HasMoreBadges { get; init; }
    public required bool ShowMediaPlaceholder { get; init; }
    public required bool ShowColorSwatch { get; init; }
    public required string? ColorValue { get; init; }
    public required string? CodeLanguage { get; init; }
    public required bool HasOcrText { get; init; }

    /// <summary>Badges are content metadata: in the discreet mode (file paths
    /// hidden) the card must not advertise "PDF/音视频" either.</summary>
    private const int MaxBadges = 3;

    private static readonly FileKindInfo.Badge GenericFileBadge = new("文件", "\uE7C3");

    public static ClipProjection Create(
        ClipEntry entry,
        string? thumbnailPath,
        bool isAvailable,
        DisplayOptions options,
        Func<string, bool> fileExists)
    {
        var title = entry.DisplayTitle ?? string.Empty;
        var preview = entry.PreviewText ?? string.Empty;
        var thumbnail = options.ShowImageThumbnails ? thumbnailPath : null;
        var previewVisible = options.ShowPreviewText;
        var fileNamesHidden = options.HideFilePaths;

        var fileSummaryText = string.Empty;
        var filePathPreview = string.Empty;
        var missingLabel = string.Empty;
        var hasMissing = false;
        var fileCount = 0;
        var hasMoreBadges = false;
        var primaryBadge = GenericFileBadge;
        IReadOnlyList<FileKindInfo.Badge> badges = Array.Empty<FileKindInfo.Badge>();

        if (entry.Kind == ClipKind.Link)
        {
            if (options.MaskUrlQuery)
            {
                preview = DisplayOptions.MaskUrl(preview);
                title = DisplayOptions.MaskUrl(title);
            }

            // The host identifies the link just as much as the path does.
            if (!previewVisible)
            {
                title = string.Empty;
            }
        }

        if (entry.Kind == ClipKind.Files)
        {
            // One parse feeds the summary, the existence probe and the badges.
            var summary = FileListSummary.FromJson(entry.FileListJson, fileExists, probeLimit: 5);
            fileCount = summary.Count;
            fileSummaryText = fileNamesHidden ? $"{summary.Count} 个文件" : summary.FileSummary;
            missingLabel = summary.ExistenceLabel;
            hasMissing = summary.HasMissing;
            filePathPreview = fileNamesHidden ? string.Empty : preview;
            preview = filePathPreview;
            if (!fileNamesHidden)
            {
                badges = BuildBadges(summary.Paths);
                primaryBadge = badges.Count > 0 ? badges[0] : GenericFileBadge;
                hasMoreBadges = summary.Paths
                    .Select(p => FileKindInfo.FromName(Path.GetFileName(p)).Label)
                    .Distinct().Count() > badges.Count;
            }
        }

        // Redaction is per card: hiding image pixels must not label a text or
        // file card as redacted, and hiding file names must not label a link.
        var hasRedactedContent = entry.Kind switch
        {
            ClipKind.Files => fileNamesHidden,
            ClipKind.Image => !options.ShowImageThumbnails,
            ClipKind.Link => !previewVisible || options.MaskUrlQuery,
            ClipKind.Color => !previewVisible,
            ClipKind.Text => !previewVisible,
            _ => false,
        };

        var hasRichText = entry.Formats.Any(f =>
            f.FormatName.Equals(ClipboardFormats.HtmlFormatName, StringComparison.OrdinalIgnoreCase) ||
            f.FormatName.Equals(ClipboardFormats.RichTextFormatName, StringComparison.OrdinalIgnoreCase));

        return new ClipProjection
        {
            Id = entry.Id,
            Kind = entry.Kind,
            DisplayTitle = title,
            SourceName = options.ShowSourceName ? NormalizeSource(entry.SourceName) : string.Empty,
            ShowSource = options.ShowSourceName,
            TimeText = SearchQuery.FormatTimestamp(entry.LastCopiedAtUtcMs),
            PreviewText = previewVisible ? preview : "内容已隐藏",
            ShowPreviewContent = previewVisible,
            PreviewBlurred = !previewVisible && isAvailable && options.HiddenContentStyle == RedactionStyle.Blur,
            PreviewRemoved = !previewVisible && options.HiddenContentStyle == RedactionStyle.Remove,
            ShowLinkTitle = entry.Kind == ClipKind.Link && previewVisible,
            HasRedactedContent = hasRedactedContent,
            ThumbnailPath = thumbnail,
            IsAvailable = isAvailable,
            IsPinned = entry.Pinned,
            HasRichText = hasRichText,
            // The header must not overflow when the redaction chip is present:
            // the rich-text marker is informational, the privacy state is not.
            ShowRichText = !hasRedactedContent && hasRichText,
            FileSummaryText = fileSummaryText,
            FilePathPreview = filePathPreview,
            ShowFilePathPreview = !fileNamesHidden && filePathPreview.Length > 0,
            FileNamesHidden = fileNamesHidden,
            FileCount = fileCount,
            HasMultipleFiles = fileCount > 1,
            FilePrimaryBadge = primaryBadge,
            MissingFilesLabel = missingLabel,
            HasMissingFiles = hasMissing,
            FileBadges = badges,
            HasMoreBadges = hasMoreBadges,
            ShowMediaPlaceholder = entry.Kind == ClipKind.Image && isAvailable && thumbnail is null,
            // The swatch IS the content: when the preview is hidden the colour
            // must not leak through it, so the swatch falls back to neutral.
            ShowColorSwatch = entry.Kind == ClipKind.Color,
            ColorValue = entry.Kind == ClipKind.Color && previewVisible &&
                         ColorToken.TryParse(preview, out var colour)
                ? colour.Canonical
                : null,
            // The language label is content metadata: hidden previews must not
            // advertise "this was C#" through it.
            CodeLanguage = entry.Kind == ClipKind.Text && previewVisible
                ? CodeSnippet.GuessLanguage(entry.PreviewText)
                : null,
            HasOcrText = entry.Kind == ClipKind.Image && !string.IsNullOrEmpty(entry.OcrText),
        };
    }

    private static IReadOnlyList<FileKindInfo.Badge> BuildBadges(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return Array.Empty<FileKindInfo.Badge>();
        }

        var badges = new List<FileKindInfo.Badge>(MaxBadges);
        foreach (var path in paths)
        {
            if (badges.Count >= MaxBadges)
            {
                break;
            }

            var badge = FileKindInfo.FromName(Path.GetFileName(path));
            if (!badges.Any(b => b.Label == badge.Label))
            {
                badges.Add(badge);
            }
        }

        return badges;
    }

    /// <summary>Legacy rows may carry the system Idle process; show Unknown instead.</summary>
    private static string NormalizeSource(string source) =>
        string.Equals(source, "Idle", StringComparison.OrdinalIgnoreCase) ? "未知来源" : source;
}
