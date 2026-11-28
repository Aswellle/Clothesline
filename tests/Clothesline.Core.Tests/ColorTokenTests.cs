using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

/// <summary>Standalone colour tokens become colour cards (docs/01 §5 P2).</summary>
public class ColorTokenTests
{
    [Theory]
    [InlineData("#abc", "#AABBCC")]
    [InlineData("#F0f", "#FF00FF")]
    [InlineData("#2F6299", "#2F6299")]
    [InlineData("#f00c", "#FF0000CC")]
    [InlineData("#2F629980", "#2F629980")]
    [InlineData("  #2F6299  ", "#2F6299")]
    public void Hex_forms_parse_and_canonicalise(string input, string expected)
    {
        Assert.True(ColorToken.TryParse(input, out var token));
        Assert.Equal(expected, token.Canonical);
    }

    [Theory]
    [InlineData("rgb(255, 0, 0)", "#FF0000")]
    [InlineData("rgb(255 0 0)", "#FF0000")]
    [InlineData("RGBA(0, 128, 0, 1)", "#008000")]
    [InlineData("rgba(255, 0, 0, 0.5)", "#FF000080")]
    [InlineData("rgba(100%, 0%, 0%, 50%)", "#FF000080")]
    public void Rgb_functions_parse_with_optional_alpha(string input, string expected)
    {
        Assert.True(ColorToken.TryParse(input, out var token));
        Assert.Equal(expected, token.Canonical);
    }

    [Theory]
    [InlineData("hsl(0, 100%, 50%)", "#FF0000")]
    [InlineData("hsl(120deg, 100%, 25%)", "#008000")]
    [InlineData("hsla(240, 100%, 50%, 0.5)", "#0000FF80")]
    public void Hsl_functions_convert_to_rgb(string input, string expected)
    {
        Assert.True(ColorToken.TryParse(input, out var token));
        Assert.Equal(expected, token.Canonical);
    }

    [Theory]
    [InlineData("Coral", "#FF7F50")]
    [InlineData("teal", "#008080")]
    public void Common_named_colours_parse(string input, string expected)
    {
        Assert.True(ColorToken.TryParse(input, out var token));
        Assert.Equal(expected, token.Canonical);
    }

    [Fact]
    public void Transparent_is_a_valid_token()
    {
        Assert.True(ColorToken.TryParse("transparent", out var token));
        Assert.Equal(0, token.A);
        Assert.Equal("#00000000", token.Canonical);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("hello world")]
    [InlineData("#12")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    [InlineData("rgb(1, 2)")]
    [InlineData("rgb()")]
    [InlineData("hsl(120, 50%)")]
    [InlineData("blue!")]
    [InlineData("coral fish")]
    [InlineData("rgba(1, 2, 3, 5)")]
    public void Prose_and_malformed_tokens_stay_rejected(string input)
    {
        Assert.False(ColorToken.TryParse(input, out _));
    }

    [Fact]
    public void Control_characters_are_rejected()
    {
        Assert.False(ColorToken.TryParse("#FF\n00", out _));
    }

    [Fact]
    public void Canonical_form_round_trips_to_the_same_colour()
    {
        Assert.True(ColorToken.TryParse("rgba(16, 98, 153, 0.5)", out var first));
        Assert.True(ColorToken.TryParse(first.Canonical, out var second));

        Assert.Equal(first, second);
    }

    [Theory]
    [InlineData("hello)")]
    [InlineData("case 3)")]
    [InlineData("1234)")]
    [InlineData("1+2)")]
    public void Closing_paren_prose_is_rejected_without_throwing(string input)
    {
        // These reach the function-parsing path via the EndsWith gate but
        // carry no open paren; TryParse must stay a try-pattern (return
        // false), never throw — a throw here aborts the whole capture.
        Assert.False(ColorToken.TryParse(input, out _));
    }
}
