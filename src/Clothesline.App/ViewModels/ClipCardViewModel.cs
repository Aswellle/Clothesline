using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>UI projection of one clip card. Immutable after creation except pin state.</summary>
public sealed class ClipCardViewModel
{
    public ClipCardViewModel(ClipEntry entry)
    {
        Id = entry.Id;
        Kind = entry.Kind;
        PreviewText = entry.PreviewText ?? string.Empty;
        DisplayTitle = entry.DisplayTitle ?? string.Empty;
        SourceName = entry.SourceName;
        TimeText = SearchQuery.FormatTimestamp(entry.LastCopiedAtUtcMs);
        IsPinned = entry.Pinned;
    }

    public Guid Id { get; }
    public ClipKind Kind { get; }
    public string PreviewText { get; }
    public string DisplayTitle { get; }
    public string SourceName { get; }
    public string TimeText { get; }
    public bool IsPinned { get; }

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
        ClipKind.Text => "\uE8E9", // document glyph (Segoe MDL2)
        ClipKind.Link => "\uE71B", // link
        ClipKind.Image => "\uEB9F", // picture
        ClipKind.Files => "\uE8B7", // folder
        _ => "\uE7C3",
    };
}
