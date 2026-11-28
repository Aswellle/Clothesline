using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class ClipClassifierTests
{
    [Theory]
    [InlineData("https://example.com")]
    [InlineData("http://example.com/path?query=1")]
    [InlineData("HTTPS://EXAMPLE.ORG/Page")]
    public void Standalone_http_urls_classify_as_link(string url)
    {
        Assert.Equal(ClipKind.Link, ClipClassifier.ClassifyText(url));
    }

    [Theory]
    [InlineData("#2F6299")]
    [InlineData("rgb(1, 2, 3)")]
    [InlineData("coral")]
    public void Standalone_colour_tokens_classify_as_color(string text)
    {
        Assert.Equal(ClipKind.Color, ClipClassifier.ClassifyText(text));
    }

    [Theory]
    [InlineData("see https://example.com for details")]
    [InlineData("https://example.com\nhttps://example.org")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows")]
    [InlineData("ftp://example.com")]
    [InlineData("https://user:pass@example.com")]
    [InlineData("https://user@example.com")]
    [InlineData("just some text")]
    [InlineData("#12345")]
    [InlineData("coral fish")]
    public void Mixed_or_unsafe_content_stays_text(string text)
    {
        Assert.Equal(ClipKind.Text, ClipClassifier.ClassifyText(text));
    }

    [Fact]
    public void Whitespace_only_text_is_rejected()
    {
        Assert.True(ClipClassifier.IsWhitespaceOnly(" \r\n\t "));
        Assert.False(ClipClassifier.IsWhitespaceOnly("hello"));
    }

    [Fact]
    public void Unicode_and_fullwidth_characters_stay_stable()
    {
        const string cjk = "中文测试：全角符号ＡＢＣ、emoji \U0001F600";
        Assert.Equal(ClipKind.Text, ClipClassifier.ClassifyText(cjk));
        Assert.Equal(cjk, ClipClassifier.BuildTextPreview(cjk));
    }

    [Fact]
    public void Preview_truncates_long_text()
    {
        var longText = new string('a', 5000);

        var preview = ClipClassifier.BuildTextPreview(longText, 2000);

        Assert.Equal(2000, preview.Length);
    }

    [Fact]
    public void Link_title_is_host()
    {
        var title = ClipClassifier.BuildLinkTitle(new Uri("https://Example.COM/Path"));

        Assert.Equal("example.com", title);
    }

    [Fact]
    public void Files_title_shows_count_and_first_name()
    {
        Assert.Equal("report.docx", ClipClassifier.BuildFilesTitle(new[] { @"C:\docs\report.docx" }));
        Assert.Equal("3 files", ClipClassifier.BuildFilesTitle(new[] { "a", "b", "c" }));
    }

    [Fact]
    public void Preview_truncation_never_splits_a_surrogate_pair()
    {
        // 1999 ASCII chars + one emoji (a surrogate pair) straddling the cut:
        // a naive slice would end the preview with a lone high surrogate,
        // which the SQLite round trip turns into U+FFFD.
        var text = new string('a', 1999) + "\U0001F600";

        var preview = ClipClassifier.BuildTextPreview(text);

        Assert.Equal(1999, preview.Length);
        Assert.True(char.IsAsciiLetterOrDigit(preview[^1]));
    }
}
