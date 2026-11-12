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
    public required string TimeText { get; init; }
    public required string PreviewText { get; init; }
    public required string? ThumbnailPath { get; init; }
    public required bool IsAvailable { get; init; }
    public required bool IsPinned { get; init; }
    public required bool HasRichText { get; init; }
    public required string FileSummaryText { get; init; }
    public required string MissingFilesLabel { get; init; }
    public required bool HasMissingFiles { get; init; }
    public required IReadOnlyList<FileKindInfo.Badge> FileBadges { get; init; }
    public required bool ShowMediaPlaceholder { get; init; }

    /// <summary>Badges are content metadata: in the discreet mode (file paths
    /// hidden) the card must not advertise "PDF/音视频" either.</summary>
    private const int MaxBadges = 3;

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

        var fileSummaryText = string.Empty;
        var missingLabel = string.Empty;
        var hasMissing = false;
        IReadOnlyList<FileKindInfo.Badge> badges = Array.Empty<FileKindInfo.Badge>();

        if (entry.Kind == ClipKind.Link && options.MaskUrlQuery)
        {
            preview = DisplayOptions.MaskUrl(preview);
            title = DisplayOptions.MaskUrl(title);
        }

        if (entry.Kind == ClipKind.Files)
        {
            // One parse feeds the summary, the existence probe and the badges.
            var summary = FileListSummary.FromJson(entry.FileListJson, fileExists, probeLimit: 5);
            fileSummaryText = options.HideFilePaths ? $"{summary.Count} 个文件" : summary.FileSummary;
            missingLabel = summary.ExistenceLabel;
            hasMissing = summary.HasMissing;
            preview = options.HideFilePaths ? string.Empty : preview;
            if (!options.HideFilePaths)
            {
                badges = BuildBadges(summary.Paths, options.HideFilePaths);
            }
        }

        return new ClipProjection
        {
            Id = entry.Id,
            Kind = entry.Kind,
            DisplayTitle = title,
            SourceName = options.ShowSourceName ? NormalizeSource(entry.SourceName) : "来源已隐藏",
            TimeText = SearchQuery.FormatTimestamp(entry.LastCopiedAtUtcMs),
            PreviewText = options.ShowPreviewText ? preview : "内容已隐藏",
            ThumbnailPath = thumbnail,
            IsAvailable = isAvailable,
            IsPinned = entry.Pinned,
            HasRichText = entry.Formats.Any(f =>
                f.FormatName.Equals(ClipboardFormats.HtmlFormatName, StringComparison.OrdinalIgnoreCase) ||
                f.FormatName.Equals(ClipboardFormats.RichTextFormatName, StringComparison.OrdinalIgnoreCase)),
            FileSummaryText = fileSummaryText,
            MissingFilesLabel = missingLabel,
            HasMissingFiles = hasMissing,
            FileBadges = badges,
            ShowMediaPlaceholder = entry.Kind == ClipKind.Image && isAvailable && thumbnail is null,
        };
    }

    private static IReadOnlyList<FileKindInfo.Badge> BuildBadges(IReadOnlyList<string> paths, bool hideFilePaths)
    {
        if (hideFilePaths || paths.Count == 0)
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
