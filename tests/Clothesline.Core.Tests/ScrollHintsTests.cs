using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class ScrollHintsTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(0.4, false)]
    [InlineData(0.6, true)]
    [InlineData(120, true)]
    public void CanScrollLeft_follows_offset_beyond_epsilon(double offset, bool expected)
    {
        Assert.Equal(expected, ScrollHints.CanScrollLeft(offset));
    }

    [Fact]
    public void CanScrollRight_false_when_everything_fits()
    {
        Assert.False(ScrollHints.CanScrollRight(0, viewport: 800, extent: 800));
    }

    [Fact]
    public void CanScrollRight_false_when_content_is_narrower_than_viewport()
    {
        Assert.False(ScrollHints.CanScrollRight(0, viewport: 800, extent: 300));
    }

    [Fact]
    public void CanScrollRight_true_when_content_extends_past_the_viewport()
    {
        Assert.True(ScrollHints.CanScrollRight(0, viewport: 800, extent: 1200));
    }

    [Fact]
    public void CanScrollRight_false_when_scrolled_to_the_end()
    {
        // 400 = extent 1200 - viewport 800: exactly the last pixel.
        Assert.False(ScrollHints.CanScrollRight(400, viewport: 800, extent: 1200));
    }

    [Fact]
    public void CanScrollRight_tolerates_sub_pixel_rounding()
    {
        Assert.False(ScrollHints.CanScrollRight(399.8, viewport: 800, extent: 1200));
        Assert.True(ScrollHints.CanScrollRight(399.2, viewport: 800, extent: 1200));
    }
}
