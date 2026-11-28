using System.IO;
using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>UI projection of one search result row.</summary>
public sealed class SearchResultViewModel
{
    public SearchResultViewModel(ClipEntry entry, string? thumbnailPath, bool isAvailable, DisplayOptions? display = null, Func<string, bool>? fileExists = null)
    {
        var options = display ?? DisplayOptions.Default;
        // File lists can contain folders: the existence probe must accept both.
        var projection = ClipProjection.Create(entry, thumbnailPath, isAvailable, options,
            fileExists ?? (path => File.Exists(path) || System.IO.Directory.Exists(path)));

        Id = projection.Id;
        Kind = projection.Kind;
        DisplayTitle = projection.DisplayTitle;
        SourceName = projection.ShowSource ? projection.SourceName : string.Empty;
        ShowSource = projection.ShowSource;
        TimeText = projection.TimeText;
        PreviewText = projection.PreviewText;
        HasOcrText = projection.HasOcrText;
        ThumbnailPath = projection.ThumbnailPath;
        IsAvailable = projection.IsAvailable;
        IsPinned = projection.IsPinned;
        CodeLanguage = projection.CodeLanguage;
        FileSummary = projection.FileSummaryText;
        MissingFilesLabel = projection.MissingFilesLabel;
        HasMissingFiles = projection.HasMissingFiles;
    }

    public Guid Id { get; }
    public ClipKind Kind { get; }
    public bool IsPinned { get; }
    public string PreviewText { get; }
    public string DisplayTitle { get; }
    public string SourceName { get; }
    public bool ShowSource { get; }
    public string TimeText { get; }
    public string? ThumbnailPath { get; }
    public bool IsAvailable { get; }
    public string FileSummary { get; }
    public string? CodeLanguage { get; }
    public string MissingFilesLabel { get; }
    public bool HasMissingFiles { get; }

    /// <summary>True when an image card carries recognised OCR text — the
    /// badge explains why it matched a text query (docs/06 §9.1 symmetry
    /// with the shelf card's OCR affordances).</summary>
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
        ClipKind.Text => "\uE8E9",
        ClipKind.Link => "\uE71B",
        ClipKind.Image => "\uEB9F",
        ClipKind.Files => "\uE8B7",
        ClipKind.Color => "\uE790",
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
