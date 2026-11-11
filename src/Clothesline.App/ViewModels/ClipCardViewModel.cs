using System.IO;
using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>UI projection of one clip card, filtered through the privacy display options.</summary>
public sealed class ClipCardViewModel
{
    public ClipCardViewModel(ClipEntry entry, string? thumbnailPath, bool isAvailable, DisplayOptions? display = null)
    {
        var options = display ?? DisplayOptions.Default;

        Id = entry.Id;
        Kind = entry.Kind;
        DisplayTitle = entry.DisplayTitle ?? string.Empty;
        TimeText = SearchQuery.FormatTimestamp(entry.LastCopiedAtUtcMs);
        IsPinned = entry.Pinned;
        IsAvailable = isAvailable;
        HasRichText = entry.Formats.Any(f =>
            f.FormatName.Equals(ClipboardFormats.HtmlFormatName, StringComparison.OrdinalIgnoreCase) ||
            f.FormatName.Equals(ClipboardFormats.RichTextFormatName, StringComparison.OrdinalIgnoreCase));

        SourceName = options.ShowSourceName ? NormalizeSource(entry.SourceName) : "来源已隐藏";
        ThumbnailPath = options.ShowImageThumbnails ? thumbnailPath : null;

        var preview = entry.PreviewText ?? string.Empty;
        if (Kind == ClipKind.Link && options.MaskUrlQuery)
        {
            preview = DisplayOptions.MaskUrl(preview);
            DisplayTitle = DisplayOptions.MaskUrl(DisplayTitle);
        }

        if (Kind == ClipKind.Files)
        {
            // Existence probes are metadata-only and bounded to a handful of paths.
            var summary = FileListSummary.FromJson(entry.FileListJson, File.Exists, probeLimit: 5);
            FileSummary = options.HideFilePaths ? $"{summary.Count} 个文件" : summary.FileSummary;
            MissingFilesLabel = summary.ExistenceLabel;
            HasMissingFiles = summary.HasMissing;
            preview = options.HideFilePaths ? string.Empty : preview;
            FileBadges = BuildFileBadges(entry.FileListJson);
        }

        PreviewText = options.ShowPreviewText ? preview : "内容已隐藏";
        AccessibleName = BuildAccessibleName(options);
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
    public IReadOnlyList<FileKindInfo.Badge> FileBadges { get; private set; } = Array.Empty<FileKindInfo.Badge>();
    public string AccessibleName { get; }

    /// <summary>True when an image card must not show the real thumbnail and
    /// should fall back to a neutral placeholder instead of an empty area.</summary>
    public bool ShowMediaPlaceholder => Kind == ClipKind.Image && IsAvailable && ThumbnailPath is null;

    /// <summary>Distinct file-type badges (at most three, then a count chip).</summary>
    private static IReadOnlyList<FileKindInfo.Badge> BuildFileBadges(string? fileListJson)
    {
        if (string.IsNullOrWhiteSpace(fileListJson))
        {
            return Array.Empty<FileKindInfo.Badge>();
        }

        try
        {
            var names = System.Text.Json.JsonSerializer.Deserialize<string[]>(fileListJson);
            if (names is null || names.Length == 0)
            {
                return Array.Empty<FileKindInfo.Badge>();
            }

            var badges = new List<FileKindInfo.Badge>();
            foreach (var name in names)
            {
                var badge = FileKindInfo.FromName(name);
                if (badges.Count >= 3)
                {
                    return badges;
                }

                if (!badges.Any(b => b.Label == badge.Label))
                {
                    badges.Add(badge);
                }
            }

            return badges;
        }
        catch (System.Text.Json.JsonException)
        {
            return Array.Empty<FileKindInfo.Badge>();
        }
    }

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

    /// <summary>Legacy rows may carry the system Idle process; show Unknown instead.</summary>
    private static string NormalizeSource(string source) =>
        string.Equals(source, "Idle", StringComparison.OrdinalIgnoreCase) ? "未知来源" : source;
}
