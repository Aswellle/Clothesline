using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>
/// Privacy-filtered content for the cursor-following drag ghost. It is built
/// from the same <see cref="ClipCardViewModel"/> the card renders, so the
/// ghost and the card can never disagree about what may be shown while the
/// payload travels across the screen: hidden names, hidden thumbnails and
/// hidden previews stay hidden in flight, too.
/// </summary>
public sealed record DragGhostContent
{
    /// <summary>Longest preview line the ghost carries; a drag ghost is a hint,
    /// not a readable document.</summary>
    public const int MaxPreviewChars = 64;

    public required ClipKind Kind { get; init; }
    public required string KindLabel { get; init; }
    public required string KindGlyph { get; init; }

    /// <summary>Text/Link/Color masked content line; empty when redacted so
    /// the ghost shows the kind chip alone.</summary>
    public required string PreviewLine { get; init; }

    /// <summary>Files: privacy-filtered summary (file name or "N 个文件").</summary>
    public required string FileSummary { get; init; }
    public required FileKindInfo.Badge FileBadge { get; init; }

    /// <summary>Image: thumbnail path; null when thumbnails are hidden or the
    /// payload is unavailable, in which case the placeholder tile shows.</summary>
    public required string? ThumbnailPath { get; init; }
    public required bool ShowMediaPlaceholder { get; init; }

    public required bool ShowColorSwatch { get; init; }

    /// <summary>Canonical "#RRGGBB[AA]"; null for a redacted colour so the
    /// swatch stays neutral, exactly like the card's swatch.</summary>
    public required string? ColorValue { get; init; }

    public required bool HasMissingFiles { get; init; }
    public required string MissingFilesLabel { get; init; }
    public required bool IsAvailable { get; init; }

    public static DragGhostContent From(ClipCardViewModel card)
    {
        var previewLine = card.Kind switch
        {
            ClipKind.Text => card.ShowPreviewContent ? FirstLine(card.PreviewText) : string.Empty,
            ClipKind.Link => card.ShowLinkTitle ? FirstLine(card.DisplayTitle) : string.Empty,
            ClipKind.Color => card.ShowPreviewContent ? FirstLine(card.DisplayTitle) : string.Empty,
            ClipKind.Image => FirstLine(card.DisplayTitle),
            _ => string.Empty,
        };

        return new DragGhostContent
        {
            Kind = card.Kind,
            KindLabel = card.KindLabel,
            KindGlyph = card.KindGlyph,
            PreviewLine = previewLine,
            FileSummary = card.FileSummary,
            FileBadge = card.FilePrimaryBadge,
            ThumbnailPath = card.ThumbnailPath,
            ShowMediaPlaceholder = card.ShowMediaPlaceholder,
            ShowColorSwatch = card.ShowColorSwatch,
            ColorValue = card.ColorValue,
            HasMissingFiles = card.HasMissingFiles,
            MissingFilesLabel = card.MissingFilesLabel,
            IsAvailable = card.IsAvailable,
        };
    }

    /// <summary>First line only, ellipsised at the cap — never the full body.</summary>
    private static string FirstLine(string text)
    {
        var line = text;
        var newline = line.IndexOf('\n');
        if (newline >= 0)
        {
            line = line[..newline].TrimEnd('\r');
        }

        line = line.Trim();
        return line.Length <= MaxPreviewChars ? line : line[..MaxPreviewChars] + "…";
    }
}
