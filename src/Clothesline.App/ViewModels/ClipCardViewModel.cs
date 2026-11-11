using System.IO;
using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>UI projection of one clip card.</summary>
public sealed class ClipCardViewModel
{
    public ClipCardViewModel(ClipEntry entry, string? thumbnailPath, bool isAvailable)
    {
        Id = entry.Id;
        Kind = entry.Kind;
        PreviewText = entry.PreviewText ?? string.Empty;
        DisplayTitle = entry.DisplayTitle ?? string.Empty;
        SourceName = entry.SourceName;
        TimeText = SearchQuery.FormatTimestamp(entry.LastCopiedAtUtcMs);
        IsPinned = entry.Pinned;
        ThumbnailPath = thumbnailPath; // already resolved to an absolute path by the caller
        IsAvailable = isAvailable;
        HasRichText = entry.Formats.Any(f =>
            f.FormatName.Equals(ClipboardFormats.HtmlFormatName, StringComparison.OrdinalIgnoreCase) ||
            f.FormatName.Equals(ClipboardFormats.RichTextFormatName, StringComparison.OrdinalIgnoreCase));

        if (entry.Kind == ClipKind.Files)
        {
            // Metadata-only existence probe, bounded to a handful of paths per card.
            var summary = FileListSummary.FromJson(entry.FileListJson, File.Exists, probeLimit: 5);
            FileSummary = summary.FileSummary;
            MissingFilesLabel = summary.ExistenceLabel;
            HasMissingFiles = summary.HasMissing;
        }

        AccessibleName = BuildAccessibleName();
    }

    public Guid Id { get; }
    public ClipKind Kind { get; }
    public string PreviewText { get; }
    public string DisplayTitle { get; }
    public string SourceName { get; }
    public string TimeText { get; }
    public bool IsPinned { get; }
    public string? ThumbnailPath { get; }
    public bool IsAvailable { get; }
    public bool HasRichText { get; }
    public string FileSummary { get; private set; } = string.Empty;
    public string MissingFilesLabel { get; private set; } = string.Empty;
    public bool HasMissingFiles { get; private set; }
    public string AccessibleName { get; }

    public string KindLabel => Kind switch
    {
        ClipKind.Text => "文本",
        ClipKind.Link => "链接",
        ClipKind.Image => "图片",
        ClipKind.Files => "文件",
        _ => string.Empty,
    };

    public string KindGlyph => Kind switch
    {
        ClipKind.Text => "\uE8E9", // document
        ClipKind.Link => "\uE71B", // link
        ClipKind.Image => "\uEB9F", // picture
        ClipKind.Files => "\uE8B7", // folder
        _ => "\uE7C3",
    };

    private string BuildAccessibleName()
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
        return $"{KindLabel}卡片：{summary}，来源 {SourceName}{pinned}{unavailable}";
    }
}
