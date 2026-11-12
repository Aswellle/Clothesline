using Clothesline.App.ViewModels;
using Clothesline.Core;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>Privacy projection shared by shelf cards and search rows.</summary>
public class ClipProjectionTests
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

    private static ClipEntry Link(string url) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Link,
        PreviewText = url,
        DisplayTitle = "example.com",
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

    private static ClipProjection Project(ClipEntry entry, DisplayOptions? options = null, string? thumb = null, bool available = true, Func<string, bool>? exists = null) =>
        ClipProjection.Create(entry, thumb, available, options ?? DisplayOptions.Default, exists ?? (_ => true));

    [Fact]
    public void Default_projection_reveals_content()
    {
        var p = Project(Text("hello"));
        Assert.Equal("hello", p.PreviewText);
        Assert.Equal("Notepad", p.SourceName);
        Assert.True(p.IsAvailable);
    }

    [Fact]
    public void Idle_source_is_reported_as_unknown()
    {
        Assert.Equal("未知来源", Project(Text("x", source: "Idle")).SourceName);
    }

    [Fact]
    public void Discreet_hides_source_preview_thumbnail_and_file_badges()
    {
        var entry = Files(@"C:\a\video.mp4", @"C:\a\report.pdf");
        var p = Project(entry, DisplayOptions.Discreet, thumb: @"C:\thumbs\1.png");

        Assert.Equal("来源已隐藏", p.SourceName);
        Assert.Equal("内容已隐藏", p.PreviewText);
        Assert.Null(p.ThumbnailPath);
        Assert.Empty(p.FileBadges);
        Assert.Equal("2 个文件", p.FileSummaryText);
    }

    [Fact]
    public void Link_query_is_masked_when_requested_and_title_too()
    {
        var p = Project(Link("https://example.com/page?token=abc#frag"), new DisplayOptions { MaskUrlQuery = true });
        Assert.Equal("https://example.com/page", p.PreviewText);
        Assert.Equal("example.com", p.DisplayTitle);
    }

    [Fact]
    public void File_projection_builds_distinct_badges_from_one_parse()
    {
        var calls = 0;
        var p = Project(
            Files(@"C:\a\clip.mp4", @"C:\a\sheet.xlsx", @"C:\a\bundle.zip", @"C:\a\clip2.mp4"),
            exists: _ => { calls++; return true; });

        Assert.Equal(new[] { "音视频", "表格", "压缩包" }, p.FileBadges.Select(b => b.Label));
        Assert.True(calls <= 5, $"existence probe should stay bounded, saw {calls}");
    }

    [Fact]
    public void File_projection_reports_missing_files_and_keeps_the_count()
    {
        var p = Project(
            Files(@"C:\a\one.txt", @"C:\a\gone.txt"),
            exists: path => !path.EndsWith("gone.txt", StringComparison.Ordinal));

        Assert.True(p.HasMissingFiles);
        Assert.Contains("1", p.MissingFilesLabel);
        Assert.Equal("one.txt 等 2 项", p.FileSummaryText);
    }

    [Fact]
    public void Image_without_thumbnail_shows_the_placeholder_when_available()
    {
        var p = Project(Image(), new DisplayOptions { ShowImageThumbnails = false }, thumb: @"C:\thumbs\x.png");
        Assert.Null(p.ThumbnailPath);
        Assert.True(p.ShowMediaPlaceholder);
    }

    [Fact]
    public void Unavailable_image_does_not_claim_a_placeholder()
    {
        var p = Project(Image(), available: false, thumb: null);
        Assert.False(p.ShowMediaPlaceholder);
    }

    [Fact]
    public void Rich_text_is_flagged_for_both_braces_formats()
    {
        var entry = Text("styled");
        entry.Formats = new[]
        {
            new ClipFormatRecord(1, ClipboardFormats.HtmlFormatName, "p/1", 3, "sha"),
        };
        Assert.True(Project(entry).HasRichText);
    }

    [Fact]
    public void Both_view_models_share_the_same_projection()
    {
        var entry = Link("https://example.com/p?q=1");
        var options = new DisplayOptions { MaskUrlQuery = true, ShowSourceName = false };

        var card = new ClipCardViewModel(entry, null, true, options);
        var row = new SearchResultViewModel(entry, null, true, options);

        Assert.Equal(card.PreviewText, row.PreviewText);
        Assert.Equal(card.DisplayTitle, row.DisplayTitle);
        Assert.Equal(card.SourceName, row.SourceName);
    }
}
