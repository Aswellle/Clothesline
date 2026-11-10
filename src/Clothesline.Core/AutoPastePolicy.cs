namespace Clothesline.Core;

public enum AutoPasteAction
{
    Paste,
    CopyOnlyTargetChanged,
    CopyOnlyPassword,
}

/// <summary>
/// Pure decision policy for opt-in auto-paste (ADR-009): paste only when the
/// recorded foreground target still exists with the same PID and the focused
/// element is not a password field; otherwise fall back to copy-only. The
/// status string must reflect the actual outcome — never overclaim.
/// </summary>
public static class AutoPastePolicy
{
    public static AutoPasteAction Evaluate(
        bool targetWindowExists,
        bool pidMatches,
        bool isOwnWindow,
        bool focusedIsPassword)
    {
        if (isOwnWindow || !targetWindowExists || !pidMatches)
        {
            return AutoPasteAction.CopyOnlyTargetChanged;
        }

        return focusedIsPassword ? AutoPasteAction.CopyOnlyPassword : AutoPasteAction.Paste;
    }

    public static string StatusText(AutoPasteAction action, string targetName) => action switch
    {
        AutoPasteAction.Paste => $"已粘贴到 {targetName}",
        AutoPasteAction.CopyOnlyPassword => "已复制（目标为密码框，未自动粘贴）",
        _ => "已复制（目标已变化，未自动粘贴）",
    };
}
