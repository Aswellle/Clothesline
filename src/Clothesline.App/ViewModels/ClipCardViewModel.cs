using System.IO;
using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>UI projection of one clip card, filtered through the privacy display options.</summary>
public sealed class ClipCardViewModel
{
    public ClipCardViewModel(ClipEntry entry, string? thumbnailPath, bool isAvailable, DisplayOptions? display = null)
    {
        var options = display ?? DisplayOptions.Default;
        // File lists can contain folders: the existence probe must accept both.
        var projection = ClipProjection.Create(entry, thumbnailPath, isAvailable, options,
            path => File.Exists(path) || System.IO.Directory.Exists(path));

        Id = projection.Id;
        Kind = projection.Kind;
        DisplayTitle = projection.DisplayTitle;
        SourceName = projection.SourceName;
        ShowSource = projection.ShowSource;
        TimeText = projection.TimeText;
        PreviewText = projection.PreviewText;
        ShowPreviewContent = projection.ShowPreviewContent;
        PreviewBlurred = projection.PreviewBlurred;
        PreviewRemoved = projection.PreviewRemoved;
        ShowLinkTitle = projection.ShowLinkTitle;
        HasRedactedContent = projection.HasRedactedContent;
        ThumbnailPath = projection.ThumbnailPath;
        IsAvailable = projection.IsAvailable;
        IsPinned = projection.IsPinned;
        HasRichText = projection.HasRichText;
        ShowRichText = projection.ShowRichText;
        FileSummary = projection.FileSummaryText;
        FilePathPreview = projection.FilePathPreview;
        ShowFilePathPreview = projection.ShowFilePathPreview;
        FileNamesHidden = projection.FileNamesHidden;
        FileCount = projection.FileCount;
        HasMultipleFiles = projection.HasMultipleFiles;
        FilePrimaryBadge = projection.FilePrimaryBadge;
        MissingFilesLabel = projection.MissingFilesLabel;
        HasMissingFiles = projection.HasMissingFiles;
        FileBadges = projection.FileBadges;
        HasMoreBadges = projection.HasMoreBadges;
        ShowMediaPlaceholder = projection.ShowMediaPlaceholder;
        ShowColorSwatch = projection.ShowColorSwatch;
        ColorValue = projection.ColorValue;
        CodeLanguage = projection.CodeLanguage;
        HasOcrText = projection.HasOcrText;

        AccessibleName = BuildAccessibleName(options);
    }

    public Guid Id { get; }
    public ClipKind Kind { get; }
    public string PreviewText { get; }
    public string DisplayTitle { get; }
    public string SourceName { get; }
    public bool ShowSource { get; }
    public string TimeText { get; }
    public bool IsPinned { get; }
    public bool ShowPreviewContent { get; }
    public bool PreviewBlurred { get; }
    public bool PreviewRemoved { get; }
    public bool ShowLinkTitle { get; }
    public bool HasRedactedContent { get; }
    public string? ThumbnailPath { get; }
    public bool IsAvailable { get; }
    public bool HasRichText { get; }
    public bool ShowRichText { get; }
    public string FileSummary { get; }
    public string FilePathPreview { get; }
    public bool ShowFilePathPreview { get; }
    public bool FileNamesHidden { get; }
    public int FileCount { get; }
    public bool HasMultipleFiles { get; }
    public FileKindInfo.Badge FilePrimaryBadge { get; }
    public string MissingFilesLabel { get; }
    public bool HasMissingFiles { get; }
    public IReadOnlyList<FileKindInfo.Badge> FileBadges { get; }

    /// <summary>True when the list carries more distinct file types than the three shown badges.</summary>
    public bool HasMoreBadges { get; }
    public string AccessibleName { get; }

    /// <summary>True when an image card must not show the real thumbnail and
    /// should fall back to a neutral placeholder instead of an empty area.</summary>
    public bool ShowMediaPlaceholder { get; }

    public bool ShowColorSwatch { get; }

    /// <summary>Canonical "#RRGGBB[AA]" for colour cards; null when redacted so the swatch stays neutral.</summary>
    public string? ColorValue { get; }

    /// <summary>Language label for code-like text cards; null for prose and redacted cards.</summary>
    public string? CodeLanguage { get; }

    /// <summary>True when the image card already carries locally recognised text.</summary>
    public bool HasOcrText { get; }

    public string KindLabel => Kind switch
    {
        ClipKind.Text => "文本",
        ClipKind.Link => "链接",
        ClipKind.Image => "图片",
        ClipKind.Files => "文件",
        ClipKind.Color => "颜色",
        _ => string.Empty,
    };

    public string KindGlyph => Kind switch
    {
        ClipKind.Text => "\uE8E9", // document
        ClipKind.Link => "\uE71B", // link
        ClipKind.Image => "\uEB9F", // picture
        ClipKind.Files => "\uE8B7", // folder
        ClipKind.Color => "\uE790", // colour palette
        _ => "\uE7C3",
    };

    private string BuildAccessibleName(DisplayOptions options)
    {
        var summary = Kind switch
        {
            ClipKind.Files => FileSummary,
            ClipKind.Image => $"{DisplayTitle} 图片".Trim(),
            _ => PreviewText,
        };

        summary = summary.ReplaceLineEndings(" ");
        if (summary.Length > 80)
        {
            summary = summary[..80] + "…";
        }

        var pinned = IsPinned ? "，已置顶" : string.Empty;
        var unavailable = IsAvailable ? string.Empty : "，内容不可用";
        var source = options.ShowSourceName ? $"，来源 {SourceName}" : string.Empty;
        return $"{KindLabel}卡片：{summary}{source}{pinned}{unavailable}";
    }
}
