using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class DisplayOptionsTests
{
    [Fact]
    public void Default_reveals_everything()
    {
        var options = DisplayOptions.Default;

        Assert.True(options.ShowSourceName);
        Assert.True(options.ShowPreviewText);
        Assert.True(options.ShowImageThumbnails);
        Assert.False(options.MaskUrlQuery);
        Assert.False(options.HideFilePaths);
        Assert.Equal(RedactionStyle.Blur, options.HiddenContentStyle);
    }

    [Fact]
    public void Discreet_hides_identifying_content()
    {
        var options = DisplayOptions.Discreet;

        Assert.False(options.ShowSourceName);
        Assert.False(options.ShowPreviewText);
        Assert.False(options.ShowImageThumbnails);
        Assert.True(options.MaskUrlQuery);
        Assert.True(options.HideFilePaths);
        Assert.Equal(RedactionStyle.Remove, options.HiddenContentStyle);
    }

    [Theory]
    [InlineData("https://example.com/page?token=abc#frag", "https://example.com/page")]
    [InlineData("https://example.com/page#section", "https://example.com/page")]
    [InlineData("https://example.com/page", "https://example.com/page")]
    [InlineData("plain text", "plain text")]
    [InlineData("", "")]
    [InlineData("?", "")]
    [InlineData("#", "")]
    [InlineData("https://example.com/a?x=1#y", "https://example.com/a")]
    [InlineData("file:///C:/folder/file.txt", "file:///C:/folder/file.txt")]
    public void MaskUrl_strips_query_and_fragment(string input, string expected)
    {
        Assert.Equal(expected, DisplayOptions.MaskUrl(input));
    }

    [Theory]
    [InlineData("remove", RedactionStyle.Remove)]
    [InlineData("REMOVE", RedactionStyle.Remove)]
    [InlineData("blur", RedactionStyle.Blur)]
    [InlineData("unknown", RedactionStyle.Blur)]
    [InlineData("", RedactionStyle.Blur)]
    public void Hidden_content_style_is_parsed_leniently(string stored, RedactionStyle expected)
    {
        var settings = new AppSettings { HiddenContentStyle = stored };

        Assert.Equal(expected, settings.ToDisplayOptions().HiddenContentStyle);
    }

    [Fact]
    public void Settings_round_trip_keeps_privacy_and_autohide_values()
    {
        var settings = new AppSettings
        {
            ShowSourceName = false,
            ShowPreviewText = false,
            ShowImageThumbnails = false,
            MaskUrlQuery = true,
            HideFilePaths = true,
            HiddenContentStyle = "remove",
            AutoHideSeconds = 3,
        };

        var restored = AppSettings.FromJson(settings.ToJson());

        Assert.False(restored.ShowSourceName);
        Assert.False(restored.ShowPreviewText);
        Assert.False(restored.ShowImageThumbnails);
        Assert.True(restored.MaskUrlQuery);
        Assert.True(restored.HideFilePaths);
        Assert.Equal("remove", restored.HiddenContentStyle);
        Assert.Equal(3, restored.AutoHideSeconds);

        var display = restored.ToDisplayOptions();
        Assert.False(display.ShowSourceName);
        Assert.True(display.MaskUrlQuery);
        Assert.Equal(RedactionStyle.Remove, display.HiddenContentStyle);
    }

    [Fact]
    public void Legacy_settings_json_defaults_to_visible_content_and_blurred_redaction()
    {
        var legacy = """{"AutoShowOnCopy":true,"Theme":"dark"}""";

        var settings = AppSettings.FromJson(legacy);

        Assert.True(settings.ShowSourceName);
        Assert.True(settings.ShowPreviewText);
        Assert.True(settings.ShowImageThumbnails);
        Assert.Equal("blur", settings.HiddenContentStyle);
        Assert.Equal(RedactionStyle.Blur, settings.ToDisplayOptions().HiddenContentStyle);
        Assert.Equal(8, settings.AutoHideSeconds);
    }
}
