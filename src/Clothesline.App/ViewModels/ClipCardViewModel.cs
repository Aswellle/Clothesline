using System.IO;
using System.Text.Json;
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

        if (entry.Kind == ClipKind.Files && entry.FileListJson is not null)
        {
            try
            {
                var paths = JsonSerializer.Deserialize<string[]>(entry.FileListJson);
                if (paths is { Length: > 0 })
                {
                    FileCount = paths.Length;
                    var firstName = Path.GetFileName(paths[0]);
                    FileSummary = paths.Length == 1 ? firstName : $"{firstName} 等 {paths.Length} 项";
                }
            }
            catch (JsonException)
            {
                FileSummary = "文件列表损坏";
            }
        }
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
    public int FileCount { get; }
    public string FileSummary { get; } = string.Empty;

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
}
