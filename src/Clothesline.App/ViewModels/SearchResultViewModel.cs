using System.IO;
using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>UI projection of one search result row.</summary>
public sealed class SearchResultViewModel
{
    public SearchResultViewModel(ClipEntry entry, string? thumbnailPath, bool isAvailable)
    {
        Id = entry.Id;
        Kind = entry.Kind;
        PreviewText = entry.PreviewText ?? string.Empty;
        DisplayTitle = entry.DisplayTitle ?? string.Empty;
        SourceName = entry.SourceName;
        TimeText = SearchQuery.FormatTimestamp(entry.LastCopiedAtUtcMs);
        ThumbnailPath = thumbnailPath;
        IsAvailable = isAvailable;

        if (entry.Kind == ClipKind.Files)
        {
            var summary = FileListSummary.FromJson(entry.FileListJson, File.Exists, probeLimit: 5);
            FileSummary = summary.FileSummary;
            MissingFilesLabel = summary.ExistenceLabel;
            HasMissingFiles = summary.HasMissing;
        }
    }

    public Guid Id { get; }
    public ClipKind Kind { get; }
    public string PreviewText { get; }
    public string DisplayTitle { get; }
    public string SourceName { get; }
    public string TimeText { get; }
    public string? ThumbnailPath { get; }
    public bool IsAvailable { get; }
    public string FileSummary { get; } = string.Empty;
    public string MissingFilesLabel { get; } = string.Empty;
    public bool HasMissingFiles { get; }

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
        ClipKind.Text => "\uE8E9",
        ClipKind.Link => "\uE71B",
        ClipKind.Image => "\uEB9F",
        ClipKind.Files => "\uE8B7",
        _ => "\uE7C3",
    };

    /// <summary>One-line description used by the primary row text.</summary>
    public string PrimaryText => Kind switch
    {
        ClipKind.Files => FileSummary,
        ClipKind.Image => DisplayTitle.Length > 0 ? $"图片 · {DisplayTitle}" : "图片",
        ClipKind.Link or ClipKind.Text => PreviewText.ReplaceLineEndings(" "),
        _ => PreviewText,
    };
}
