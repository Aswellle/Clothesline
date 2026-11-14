using System.IO;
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

    private static ClipEntry Color(string token) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Color,
        PreviewText = token,
        DisplayTitle = token,
        SourceName = "PowerToys",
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
        Assert.True(p.ShowSource);
        Assert.True(p.ShowPreviewContent);
        Assert.False(p.HasRedactedContent);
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

        Assert.Equal(string.Empty, p.SourceName);
        Assert.False(p.ShowSource);
        Assert.Equal("内容已隐藏", p.PreviewText);
        Assert.Null(p.ThumbnailPath);
        Assert.Empty(p.FileBadges);
        Assert.Equal("2 个文件", p.FileSummaryText);
        Assert.True(p.FileNamesHidden);
        Assert.False(p.ShowFilePathPreview);
        Assert.Equal("文件", p.FilePrimaryBadge.Label);
        Assert.True(p.PreviewRemoved);
        Assert.False(p.PreviewBlurred);
        Assert.True(p.HasRedactedContent);
    }

    [Fact]
    public void Hidden_preview_defaults_to_a_blurred_placeholder_without_the_original_text()
    {
        var p = Project(Text("secret text"), new DisplayOptions { ShowPreviewText = false });

        Assert.Equal("内容已隐藏", p.PreviewText);
        Assert.False(p.ShowPreviewContent);
        Assert.True(p.PreviewBlurred);
        Assert.False(p.PreviewRemoved);
        Assert.DoesNotContain("secret", p.PreviewText);
    }

    [Fact]
    public void Remove_style_leaves_no_preview_content_or_placeholder()
    {
        var p = Project(Text("secret text"), new DisplayOptions
        {
            ShowPreviewText = false,
            HiddenContentStyle = RedactionStyle.Remove,
        });

        Assert.Equal("内容已隐藏", p.PreviewText);
        Assert.True(p.PreviewRemoved);
        Assert.False(p.PreviewBlurred);
        Assert.True(p.HasRedactedContent);
    }

    [Fact]
    public void Redaction_is_scoped_to_the_card_type()
    {
        var options = new DisplayOptions { ShowImageThumbnails = false };

        Assert.False(Project(Text("hello"), options).HasRedactedContent);
        Assert.False(Project(Files(@"C:\a\report.pdf"), options).HasRedactedContent);
        Assert.False(Project(Link("https://example.com/page"), options).HasRedactedContent);
        Assert.True(Project(Image(), options).HasRedactedContent);
    }

    [Fact]
    public void Masked_query_marks_only_the_link_card_as_redacted()
    {
        var options = new DisplayOptions { MaskUrlQuery = true };

        Assert.True(Project(Link("https://example.com/p?q=1"), options).HasRedactedContent);
        Assert.False(Project(Text("plain"), options).HasRedactedContent);
    }

    [Fact]
    public void Hidden_preview_on_an_unavailable_card_does_not_promise_blurred_original()
    {
        var p = Project(
            Text("secret text"),
            new DisplayOptions { ShowPreviewText = false },
            available: false);

        Assert.False(p.PreviewBlurred);
        Assert.True(p.HasRedactedContent);
        Assert.Equal("内容已隐藏", p.PreviewText);
        Assert.False(p.IsAvailable);
    }

    [Fact]
    public void Hidden_file_names_keep_the_missing_count_without_leaking_names()
    {
        var p = Project(
            Files(@"C:\private\客户名单.xlsx"),
            new DisplayOptions { HideFilePaths = true },
            exists: _ => false);

        Assert.Equal("1 个文件", p.FileSummaryText);
        Assert.True(p.HasMissingFiles);
        Assert.Equal("文件已不存在", p.MissingFilesLabel);
        Assert.DoesNotContain("客户名单", p.MissingFilesLabel);
        Assert.DoesNotContain("客户名单", p.FileSummaryText);
        Assert.DoesNotContain("客户名单", p.FilePathPreview);
    }

    [Fact]
    public void Search_row_uses_the_same_redacted_text_and_hides_the_source()
    {
        var entry = Link("https://example.com/private?q=1");
        var options = new DisplayOptions { ShowPreviewText = false, ShowSourceName = false };
        var row = new SearchResultViewModel(entry, null, true, options);

        Assert.Equal("内容已隐藏", row.PrimaryText);
        Assert.Equal(string.Empty, row.SourceName);
        Assert.False(row.ShowSource);
        Assert.Equal(string.Empty, row.DisplayTitle);
    }

    [Fact]
    public void Search_row_exposes_the_ocr_badge_only_for_images_with_recognised_text()
    {
        var plain = Image();
        var recognised = Image();
        recognised.OcrText = "LIVE CHECK 7319";
        var textCard = Text("just words");

        Assert.False(new SearchResultViewModel(plain, null, true).HasOcrText);
        Assert.True(new SearchResultViewModel(recognised, null, true).HasOcrText);
        // The badge marks searchable pictures only; a text card that merely
        // contains words must not advertise OCR.
        Assert.False(new SearchResultViewModel(textCard, null, true).HasOcrText);
    }

    [Fact]
    public void Rich_text_badge_yields_to_the_redaction_chip()
    {
        var entry = Text("styled");
        entry.Formats = new[]
        {
            new ClipFormatRecord(1, ClipboardFormats.HtmlFormatName, "p/1", 3, "sha"),
        };

        var visible = Project(entry);
        var redacted = Project(entry, new DisplayOptions { ShowPreviewText = false });

        Assert.True(visible.HasRichText);
        Assert.True(visible.ShowRichText);
        Assert.True(redacted.HasRichText);
        Assert.False(redacted.ShowRichText);
    }

    [Fact]
    public void Colour_card_exposes_the_canonical_swatch_and_token()
    {
        var card = new ClipCardViewModel(Color("#2f6299"), null, true);

        Assert.True(card.ShowColorSwatch);
        Assert.Equal("#2F6299", card.ColorValue);
        Assert.Equal("颜色", card.KindLabel);
        Assert.False(card.HasRedactedContent);
    }

    [Fact]
    public void Redacted_colour_card_hides_the_swatch_value()
    {
        var card = new ClipCardViewModel(Color("#2f6299"), null, true, new DisplayOptions { ShowPreviewText = false });

        Assert.Null(card.ColorValue);
        Assert.True(card.ShowColorSwatch);
        Assert.True(card.HasRedactedContent);
        Assert.Equal("内容已隐藏", card.PreviewText);
    }

    [Fact]
    public void Search_row_primary_text_uses_the_colour_token()
    {
        var row = new SearchResultViewModel(Color("rgb(1, 2, 3)"), null, true);

        Assert.Equal("rgb(1, 2, 3)", row.PrimaryText);
        Assert.Equal("颜色", row.KindLabel);
    }

    [Fact]
    public void Code_like_text_gets_a_language_label_and_prose_does_not()
    {
        const string json = "{\n    \"name\": \"clothesline\",\n    \"port\": 8080\n}";

        var code = Project(Text(json));
        var prose = Project(Text("这是一段普通中文说明，讲的是今天的会议安排和后续计划，没有任何代码结构。"));

        Assert.Equal("JSON", code.CodeLanguage);
        Assert.Null(prose.CodeLanguage);
    }

    [Fact]
    public void Redacted_text_card_does_not_advertise_its_language()
    {
        const string csharp = "using System;\nnamespace Demo {\n    public class Greeter { }\n}";

        var visible = Project(Text(csharp));
        var redacted = Project(Text(csharp), new DisplayOptions { ShowPreviewText = false });

        Assert.Equal("C#", visible.CodeLanguage);
        Assert.Null(redacted.CodeLanguage);
    }

    [Fact]
    public void Hidden_link_preview_also_hides_the_host_title()
    {
        var p = Project(Link("https://example.com/page"), new DisplayOptions { ShowPreviewText = false });

        Assert.Equal(string.Empty, p.DisplayTitle);
        Assert.False(p.ShowLinkTitle);
    }

    [Fact]
    public void Visible_link_keeps_the_host_title()
    {
        var p = Project(Link("https://example.com/page"));

        Assert.Equal("example.com", p.DisplayTitle);
        Assert.True(p.ShowLinkTitle);
    }

    [Fact]
    public void File_projection_chooses_the_first_visible_kind_for_the_cover()
    {
        var p = Project(Files(@"C:\a\report.pdf", @"C:\a\clip.mp4"));

        Assert.Equal("PDF", p.FilePrimaryBadge.Label);
        Assert.Equal(2, p.FileCount);
        Assert.True(p.HasMultipleFiles);
        Assert.True(p.ShowFilePathPreview);
        Assert.Contains("report.pdf", p.FilePathPreview);
        Assert.Equal(new[] { "PDF", "音视频" }, p.FileBadges.Select(b => b.Label));
    }

    [Fact]
    public void Sixteen_distinct_types_show_three_badges_and_an_overflow_marker()
    {
        var paths = new[]
        {
            @"C:\m\a.exe", @"C:\m\b.zip", @"C:\m\c.sqlite", @"C:\m\d.ttf", @"C:\m\e.jpg", @"C:\m\f.md",
            @"C:\m\g.mp4", @"C:\m\h.glb", @"C:\m\i.pdf", @"C:\m\j.epub", @"C:\m\k.iso", @"C:\m\l.psd",
            @"C:\m\m.docx", @"C:\m\n.xlsx", @"C:\m\o.pptx", @"C:\m\p.html",
        };
        var p = Project(Files(paths));

        Assert.Equal(3, p.FileBadges.Count);
        Assert.True(p.HasMoreBadges);
        Assert.Equal("安装包", p.FilePrimaryBadge.Label);
    }

    [Fact]
    public void Fewer_than_four_distinct_types_show_no_overflow_marker()
    {
        var p = Project(Files(@"C:\m\报告.pdf", @"C:\m\图.png", @"C:\m\歌.mp3"));

        Assert.Equal(3, p.FileBadges.Count);
        Assert.False(p.HasMoreBadges);
    }

    [Fact]
    public void Hidden_file_names_keep_the_count_but_not_the_names_or_kind()
    {
        var p = Project(
            Files(@"C:\a\report.pdf"),
            new DisplayOptions { HideFilePaths = true });

        Assert.Equal("1 个文件", p.FileSummaryText);
        Assert.Empty(p.FileBadges);
        Assert.Equal("文件", p.FilePrimaryBadge.Label);
        Assert.False(p.HasMultipleFiles);
        Assert.True(p.FileNamesHidden);
        Assert.False(p.ShowFilePathPreview);
        Assert.DoesNotContain("report", p.FilePathPreview);
        Assert.True(p.HasRedactedContent);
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
    public void Folder_paths_count_as_existing_for_the_missing_files_probe()
    {
        // File lists can carry directories: File.Exists alone reports a real,
        // present folder as missing. The composed probe accepts both.
        var dir = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "clothesline-probe-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var p = Project(
                Files(dir),
                exists: path => File.Exists(path) || Directory.Exists(path));

            Assert.False(p.HasMissingFiles);
            Assert.Equal(string.Empty, p.MissingFilesLabel);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Card_viewmodel_folder_probe_does_not_flag_present_folders()
    {
        // Regression for the live-walk finding: a freshly created folder copied
        // onto the shelf showed "文件已不存在" because the probe was File.Exists.
        var dir = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "clothesline-probe-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var entry = Files(dir);
            var vm = new ClipCardViewModel(entry, thumbnailPath: null, isAvailable: true);
            Assert.False(vm.HasMissingFiles);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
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
