using Clothesline.App;
using Clothesline.Windows;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>Typed copy outcomes: auto-paste must gate on success, not on text.</summary>
public class CopyOutcomeTests
{
    [Fact]
    public async Task A_failed_copy_is_returned_unchanged_and_never_pastes()
    {
        var failed = CopyResult.Failure("原始内容不可用");

        var result = await AutoPasteService.TryPasteAfterCopyAsync(
            new ForegroundTarget(IntPtr.Zero, 0), failed);

        Assert.False(result.Succeeded);
        Assert.Equal("原始内容不可用", result.Text);
    }

    [Fact]
    public async Task A_copy_with_a_dead_target_stays_successful_and_says_paste_was_skipped()
    {
        var copied = CopyResult.Success("已复制到剪贴板");

        var result = await AutoPasteService.TryPasteAfterCopyAsync(
            new ForegroundTarget(IntPtr.Zero, 0), copied);

        Assert.True(result.Succeeded);
        Assert.Contains("未自动粘贴", result.Text);
    }

    [Fact]
    public void Success_and_failure_factories_are_distinct()
    {
        Assert.True(CopyResult.Success("已复制到剪贴板").Succeeded);
        Assert.False(CopyResult.Failure("复制失败").Succeeded);
    }
}
