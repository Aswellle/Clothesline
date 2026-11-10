using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class AutoPastePolicyTests
{
    [Fact]
    public void Paste_when_target_is_intact_and_not_password()
    {
        Assert.Equal(AutoPasteAction.Paste,
            AutoPastePolicy.Evaluate(targetWindowExists: true, pidMatches: true, isOwnWindow: false, focusedIsPassword: false));
    }

    [Fact]
    public void Copy_only_when_target_window_is_gone_or_pid_changed()
    {
        Assert.Equal(AutoPasteAction.CopyOnlyTargetChanged,
            AutoPastePolicy.Evaluate(false, true, false, false));
        Assert.Equal(AutoPasteAction.CopyOnlyTargetChanged,
            AutoPastePolicy.Evaluate(true, false, false, false));
    }

    [Fact]
    public void Copy_only_when_target_is_one_of_our_own_windows()
    {
        Assert.Equal(AutoPasteAction.CopyOnlyTargetChanged,
            AutoPastePolicy.Evaluate(true, true, true, false));
    }

    [Fact]
    public void Copy_only_when_focused_element_is_a_password_field()
    {
        Assert.Equal(AutoPasteAction.CopyOnlyPassword,
            AutoPastePolicy.Evaluate(true, true, false, true));
    }

    [Fact]
    public void Status_strings_distinguish_outcomes()
    {
        Assert.Contains("已粘贴", AutoPastePolicy.StatusText(AutoPasteAction.Paste, "notepad"));
        Assert.Contains("未自动粘贴", AutoPastePolicy.StatusText(AutoPasteAction.CopyOnlyTargetChanged, "notepad"));
        Assert.Contains("密码框", AutoPastePolicy.StatusText(AutoPasteAction.CopyOnlyPassword, "notepad"));
    }
}
