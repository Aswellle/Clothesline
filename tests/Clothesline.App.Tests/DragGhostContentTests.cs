using Clothesline.App.ViewModels;
using Clothesline.Core;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>The drag ghost must never show more than the card it came from.</summary>
public class DragGhostContentTests
{
    private static ClipEntry Text(string preview, string? source = "Notepad") => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Text,
        PreviewText = preview,
        DisplayTitle = preview,
        SourceName = source ?? ClipEntry.SourceUnknown,
        LastCopiedAtUtcMs = 1_700_000_000_000,
    };

    private static ClipEntry Link(string url, string title) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Link,
        PreviewText = url,
        DisplayTitle = title,
        SourceName = "Chrome",
        LastCopiedAtUtcMs = 1_700_000_000_000,
    };

    private static ClipEntry Files(params string[] paths) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Files,
        PreviewText = string.Join(Environment.NewLine, paths),
        DisplayTitle = $"{paths.Length} items",
        SourceName = "Explorer",
        FileListJson = System.Text.Json.JsonSerializer.Serialize(paths),
        LastCopiedAtUtcMs = 1_700_000_000_000,
    };

    private static ClipEntry Image() => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Image,
        PreviewText = null,
        DisplayTitle = "48×32",
        SourceName = "Chrome",
        LastCopiedAtUtcMs = 1_700_000_000_000,
    };

    private static ClipEntry Color(string token) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Color,
        PreviewText = token,
        DisplayTitle = token,
        SourceName = "PowerToys",
        LastCopiedAtUtcMs = 1_700_000_000_000,
    };

    /// <summary>ClipCardViewModel probes existence with File.Exists, so the
    /// missing-file fixtures use paths that do not exist on any machine.</summary>
    private static ClipCardViewModel Card(ClipEntry entry, DisplayOptions? options = null, string? thumb = null, bool available = true) =>
        new(entry, thumb, available, options);

    private static DisplayOptions Hidden(Action<DisplayOptions>? configure = null)
    {
        var options = new DisplayOptions { ShowPreviewText = false };
        configure?.Invoke(options);
        return options;
    }

    [Fact]
    public void Text_ghost_carries_the_first_line_when_visible()
    {
        var content = DragGhostContent.From(Card(Text("first line\nsecond line")));

        Assert.Equal("first line", content.PreviewLine);
        Assert.Equal("文本", content.KindLabel);
        Assert.False(content.ShowMediaPlaceholder);
    }

    [Fact]
    public void Text_ghost_stays_empty_when_the_preview_is_hidden()
    {
        // The card would show "内容已隐藏" as a status; the ghost must not
        // dress that status up as the dragged content.
        var content = DragGhostContent.From(Card(Text("secret"), Hidden()));

        Assert.Equal(string.Empty, content.PreviewLine);
    }

    [Fact]
    public void Long_preview_is_truncated_to_the_cap()
    {
        var longText = new string('a', DragGhostContent.MaxPreviewChars + 20);
        var content = DragGhostContent.From(Card(Text(longText)));

        Assert.Equal(DragGhostContent.MaxPreviewChars + 1, content.PreviewLine.Length);
        Assert.EndsWith("…", content.PreviewLine);
    }

    [Fact]
    public void Link_ghost_carries_the_masked_title_and_survives_query_masking()
    {
        var content = DragGhostContent.From(Card(Link("https://example.com/login?token=abc", "example.com")));

        Assert.Equal("example.com", content.PreviewLine);
        Assert.DoesNotContain("token=abc", content.PreviewLine);
    }

    [Fact]
    public void Link_ghost_stays_empty_when_previews_are_hidden()
    {
        var content = DragGhostContent.From(Card(Link("https://example.com/a?b=c", "example.com"), Hidden()));

        Assert.Equal(string.Empty, content.PreviewLine);
    }

    [Fact]
    public void Image_ghost_uses_the_thumbnail_and_the_size_line()
    {
        var content = DragGhostContent.From(Card(Image(), thumb: @"C:\thumbs\1.png"));

        Assert.Equal(@"C:\thumbs\1.png", content.ThumbnailPath);
        Assert.Equal("48×32", content.PreviewLine);
        Assert.False(content.ShowMediaPlaceholder);
    }

    [Fact]
    public void Image_ghost_falls_back_to_the_placeholder_when_thumbnails_are_hidden()
    {
        // Hidden pixels must stay hidden while the user drags the card.
        var content = DragGhostContent.From(Card(Image(), new DisplayOptions { ShowImageThumbnails = false }, thumb: @"C:\thumbs\1.png"));

        Assert.Null(content.ThumbnailPath);
        Assert.True(content.ShowMediaPlaceholder);
    }

    [Fact]
    public void Files_ghost_carries_the_name_and_the_type_badge()
    {
        var content = DragGhostContent.From(Card(Files(@"C:\docs\report.pdf")));

        Assert.Equal("report.pdf", content.FileSummary);
        Assert.Equal("PDF", content.FileBadge.Label);
    }

    [Fact]
    public void Multi_file_ghost_summarises_instead_of_listing()
    {
        var content = DragGhostContent.From(Card(Files(@"C:\a\t1.txt", @"C:\b\t2.txt", @"C:\c\t3.txt")));

        Assert.Equal("t1.txt 等 3 项", content.FileSummary);
    }

    [Fact]
    public void Files_ghost_never_leaks_names_when_paths_are_hidden()
    {
        // Discreet mode: the ghost shows only the count and a generic badge.
        var content = DragGhostContent.From(Card(Files(@"C:\docs\secret-report.pdf"), DisplayOptions.Discreet));

        Assert.Equal("1 个文件", content.FileSummary);
        Assert.Equal("文件", content.FileBadge.Label);
        Assert.DoesNotContain("secret", content.FileSummary);
    }

    [Fact]
    public void Files_ghost_warns_about_missing_files()
    {
        var content = DragGhostContent.From(Card(Files(@"C:\gone\thing.txt")));

        Assert.True(content.HasMissingFiles);
        Assert.Equal("文件已不存在", content.MissingFilesLabel);
    }

    [Fact]
    public void Color_ghost_shows_the_canonical_value_when_visible()
    {
        var content = DragGhostContent.From(Card(Color("#336699")));

        Assert.True(content.ShowColorSwatch);
        Assert.Equal("#336699", content.ColorValue);
    }

    [Fact]
    public void Color_ghost_keeps_the_swatch_neutral_when_redacted()
    {
        var content = DragGhostContent.From(Card(Color("#336699"), Hidden()));

        Assert.Null(content.ColorValue);
        Assert.Equal(string.Empty, content.PreviewLine);
    }

    [Fact]
    public void Unavailable_payload_is_flagged_for_the_warning_chip()
    {
        var content = DragGhostContent.From(Card(Files(@"C:\gone\thing.txt"), available: false));

        Assert.False(content.IsAvailable);
    }
}
