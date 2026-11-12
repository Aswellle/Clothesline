using Clothesline.App;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>Toast lifecycle rules (docs/06 UX).</summary>
public class ToastPolicyTests
{
    [Theory]
    [InlineData(ToastCategory.Success, 2.4)]
    [InlineData(ToastCategory.Info, 3.2)]
    [InlineData(ToastCategory.Warning, 5.0)]
    [InlineData(ToastCategory.Failure, ToastPolicy.StickyCapSeconds)]
    public void Each_category_has_a_tuned_duration(ToastCategory category, double expected)
    {
        Assert.Equal(expected, ToastPolicy.DurationSeconds(category));
    }

    [Fact]
    public void Failures_are_sticky_others_are_not()
    {
        Assert.True(ToastPolicy.IsSticky(sticky: true, ToastCategory.Failure));
        Assert.False(ToastPolicy.IsSticky(sticky: true, ToastCategory.Warning));
        Assert.False(ToastPolicy.IsSticky(sticky: false, ToastCategory.Failure));
        Assert.False(ToastPolicy.IsSticky(sticky: false, ToastCategory.Success));
    }

    [Fact]
    public void Only_persistent_toasts_show_the_dismiss_hint()
    {
        Assert.Equal("点击关闭", ToastPolicy.Hint(ToastCategory.Failure, sticky: true));
        Assert.Null(ToastPolicy.Hint(ToastCategory.Warning, sticky: true));
        Assert.Null(ToastPolicy.Hint(ToastCategory.Success, sticky: false));
    }

    [Fact]
    public void The_sticky_cap_is_long_enough_to_act_but_not_forever()
    {
        Assert.InRange(ToastPolicy.StickyCapSeconds, 15, 60);
    }
}
