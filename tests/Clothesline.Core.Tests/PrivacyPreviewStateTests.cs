using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

/// <summary>
/// The settings privacy preview mirrors the shelf's redaction rules: each
/// switch combination must produce exactly the presentation real cards use
/// (decorative bars for blur, "内容已隐藏" for remove, query stripping, "N 个文件").
/// </summary>
public class PrivacyPreviewStateTests
{
    private static DisplayOptions Options(
        bool source = true,
        bool preview = true,
        bool paths = true,
        bool thumbs = true,
        bool maskUrl = false,
        RedactionStyle style = RedactionStyle.Blur) => new()
    {
        ShowSourceName = source,
        ShowPreviewText = preview,
        HideFilePaths = !paths,
        ShowImageThumbnails = thumbs,
        MaskUrlQuery = maskUrl,
        HiddenContentStyle = style,
    };

    [Fact]
    public void Everything_visible_shows_the_full_sample()
    {
        var s = PrivacyPreviewState.From(Options());
        Assert.True(s.ShowSource);
        Assert.Equal(PrivacyPreviewState.PreviewPresentation.Visible, s.Preview);
        Assert.Contains("q=secret", s.UrlDisplay);
        Assert.True(s.ShowFilePaths);
        Assert.Contains("Q3销售明细.xlsx", s.FilesLine);
        Assert.True(s.ShowThumbnail);
    }

    [Fact]
    public void Hiding_everything_blurs_by_default_and_keeps_the_type()
    {
        var s = PrivacyPreviewState.From(Options(source: false, preview: false, paths: false, thumbs: false));
        Assert.False(s.ShowSource);
        Assert.Equal(PrivacyPreviewState.PreviewPresentation.Blurred, s.Preview);
        Assert.False(s.ShowFilePaths);
        Assert.Equal("2 个文件", s.FilesLine);
        Assert.False(s.ShowThumbnail);
    }

    [Fact]
    public void Remove_style_uses_the_placeholder_presentation()
    {
        var s = PrivacyPreviewState.From(Options(preview: false, style: RedactionStyle.Remove));
        Assert.Equal(PrivacyPreviewState.PreviewPresentation.Removed, s.Preview);
    }

    [Fact]
    public void Masking_strips_the_query_but_keeps_the_host()
    {
        var s = PrivacyPreviewState.From(Options(maskUrl: true));
        Assert.StartsWith("https://example.com/report", s.UrlDisplay);
        Assert.DoesNotContain("secret", s.UrlDisplay);
    }

    [Fact]
    public void Masking_is_ignored_while_the_preview_text_is_hidden()
    {
        // Real cards replace the whole link line with redaction bars, so the
        // mask setting has nothing to act on.
        var s = PrivacyPreviewState.From(Options(preview: false, maskUrl: true));
        Assert.NotEqual(PrivacyPreviewState.PreviewPresentation.Visible, s.Preview);
    }

    [Fact]
    public void Files_line_falls_back_to_a_count_without_leaking_names()
    {
        var s = PrivacyPreviewState.From(Options(paths: false));
        Assert.DoesNotContain("Q3销售明细", s.FilesLine);
        Assert.Contains("2 个文件", s.FilesLine);
    }
}
